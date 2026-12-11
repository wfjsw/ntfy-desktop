using NtfyDesktop.Core.Messaging;
using NtfyDesktop.Features.Settings;
using NtfyDesktop.Features.Topics;

namespace NtfyDesktop.Features.Accounts;

// Reconciles local topics with the account's subscription list, the way ntfy web does on
// load: account entries missing locally are added, local topics missing from the account
// are removed, display names follow the account. Only servers with sync enabled and a
// credential take part; a server answering 401/403/404 is remembered as not supporting
// accounts and skipped from then on.
public sealed class AccountSyncService(
    AppSettings settings,
    INtfyAccountApi api,
    SubscriptionSyncQueue queue,
    TopicManager topics,
    IUIDispatcher ui)
{
    private readonly HashSet<Guid> _unsupported = new();
    private static readonly TimeSpan _syncInterval = TimeSpan.FromMinutes(1);
    private CancellationTokenSource? _periodicCts;
    private bool _pulling;

    // Starts a one-minute pull. Each tick simply calls PullAllAsync, which is guarded so a
    // tick that lands while the previous pull (or a manual refresh) is still running waits.
    public void Start()
    {
        if (_periodicCts is not null) return;
        _periodicCts = new CancellationTokenSource();
        _ = RunPeriodicAsync(_periodicCts.Token);
    }

    public void Stop() => _periodicCts?.Cancel();

    private async Task RunPeriodicAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(_syncInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
                await PullAllAsync(ct);
        }
        catch (OperationCanceledException) { }
    }

    public async Task PullAllAsync(CancellationToken cancellationToken = default)
    {
        if (_pulling) return;
        _pulling = true;
        try
        {
            foreach (var server in settings.Servers.ToList())
            {
            if (!server.SyncSubscriptions || !server.HasCredentials || _unsupported.Contains(server.Id)) continue;

            App.Trace($"account sync: pulling {server.DisplayLabel}");
            NtfyAccountDto? account;
            try
            {
                account = await api.GetAccountAsync(server, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                App.Trace($"account sync: pull {server.DisplayLabel} failed: {ex.Message}");
                continue;
            }

            if (account is null)
            {
                App.Trace($"account sync: {server.DisplayLabel} does not support accounts");
                _unsupported.Add(server.Id);
                continue;
            }
            App.Trace($"account sync: {server.DisplayLabel} returned {account.Subscriptions.Count} subscription(s)");

            await ui.InvokeAsync(() =>
            {
                Apply(server, account);
                return Task.CompletedTask;
            }, cancellationToken).ConfigureAwait(false);
        }
        }
        finally
        {
            _pulling = false;
        }
    }

    // Runs on the UI thread and through TopicManager, so the rail and the connections react
    // to the ordinary topic events. Pushes are suppressed: these rows came from the server.
    private void Apply(ServerConfig server, NtfyAccountDto account)
    {
        var plan = SubscriptionMerge.Build(server, settings.Topics, account);
        queue.Suppress();
        try
        {
            foreach (var (topic, displayName) in plan.Create)
                topics.AddOrUpdate(new TopicSettings
                {
                    ServerId = server.Id,
                    Name = topic,
                    DisplayName = displayName,
                    Transport = server.DefaultTransport,
                }, null);

            foreach (var (topic, displayName) in plan.Rename)
            {
                var local = settings.Topics.FirstOrDefault(t => t.ServerId == server.Id && t.Name == topic);
                if (local is null) continue;
                var edited = local.Clone();
                edited.DisplayName = displayName;
                topics.AddOrUpdate(edited, local);
            }

            foreach (var topic in plan.Delete)
            {
                var local = settings.Topics.FirstOrDefault(t => t.ServerId == server.Id && t.Name == topic);
                if (local is not null) topics.Remove(local, deleteHistory: false);
            }
        }
        finally
        {
            queue.Resume();
        }
    }
}
