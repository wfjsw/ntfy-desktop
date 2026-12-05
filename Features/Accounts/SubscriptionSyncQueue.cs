using NtfyDesktop.Features.Settings;
using NtfyDesktop.Features.Topics;

namespace NtfyDesktop.Features.Accounts;

// Pushes local topic changes to the account, one request at a time and off the caller's
// thread. Failures are traced and dropped rather than retried: the next pull reconciles
// the list, so a missed push heals on its own.
public sealed class SubscriptionSyncQueue(AppSettings settings, INtfyAccountApi api)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _tailLock = new();
    private Task _tail = Task.CompletedTask;
    private int _suppressed;

    // A pull writes topics locally; those writes must not be pushed straight back.
    public void Suppress() => Interlocked.Increment(ref _suppressed);
    public void Resume() => Interlocked.Decrement(ref _suppressed);

    /// <summary>Completes when everything queued so far has run (tests only).</summary>
    internal Task DrainAsync()
    {
        lock (_tailLock) return _tail;
    }

    public void Added(TopicSettings topic) =>
        Enqueue(topic, (server, name, displayName) => api.AddAsync(server, name, displayName, CancellationToken.None));

    public void Updated(TopicSettings topic) =>
        Enqueue(topic, (server, name, displayName) => api.RenameAsync(server, name, displayName, CancellationToken.None));

    public void Removed(TopicSettings topic) =>
        Enqueue(topic, (server, name, _) => api.RemoveAsync(server, name, CancellationToken.None));

    private void Enqueue(TopicSettings topic, Func<ServerConfig, string, string?, Task> operation)
    {
        if (Volatile.Read(ref _suppressed) > 0) return;

        var server = settings.GetServer(topic.ServerId);
        if (server is not { SyncSubscriptions: true } || !server.HasCredentials) return;

        var name = topic.Name;
        var displayName = topic.DisplayName;
        lock (_tailLock)
        {
            _tail = _tail.ContinueWith(async _ =>
            {
                await _gate.WaitAsync().ConfigureAwait(false);
                try
                {
                    await operation(server, name, displayName).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    App.Trace($"account sync: push failed ({name}): {ex.Message}");
                }
                finally
                {
                    _gate.Release();
                }
            }, TaskScheduler.Default).Unwrap();
        }
    }
}
