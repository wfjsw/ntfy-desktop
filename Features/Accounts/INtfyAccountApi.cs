using NtfyDesktop.Features.Settings;

namespace NtfyDesktop.Features.Accounts;

// The account endpoints the subscription sync drives. Split from the HTTP client so the
// merge and the push queue can be tested without a server.
public interface INtfyAccountApi
{
    /// <summary>Account and its subscriptions, or null when the server has no account support.</summary>
    Task<NtfyAccountDto?> GetAccountAsync(ServerConfig server, CancellationToken ct);

    Task AddAsync(ServerConfig server, string topic, string? displayName, CancellationToken ct);

    Task RenameAsync(ServerConfig server, string topic, string? displayName, CancellationToken ct);

    Task RemoveAsync(ServerConfig server, string topic, CancellationToken ct);
}
