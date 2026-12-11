using Microsoft.Extensions.Hosting;

namespace NtfyDesktop.Features.Accounts;

// Starts the account pull in the background once the host is up. Connections pick the
// merged topics up through the ordinary topic events, so startup never waits on the network.
public sealed class AccountStartupService(AccountSyncService sync) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _ = sync.PullAllAsync(cancellationToken);
        sync.Start();
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        sync.Stop();
        return Task.CompletedTask;
    }
}
