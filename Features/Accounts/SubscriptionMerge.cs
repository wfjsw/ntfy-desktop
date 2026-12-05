using NtfyDesktop.Features.Settings;
using NtfyDesktop.Features.Topics;

namespace NtfyDesktop.Features.Accounts;

// Turns the account's subscription list plus the local topics into the operations that
// bring the local list in line with the account. Membership follows the account, exactly
// like ntfy web's sync: an entry missing locally is added, a local topic missing from the
// account is removed, and display names follow the account.
internal static class SubscriptionMerge
{
    internal sealed record Plan(
        List<(string Topic, string? DisplayName)> Create,
        List<(string Topic, string? DisplayName)> Rename,
        List<string> Delete);

    public static Plan Build(ServerConfig server, IEnumerable<TopicSettings> allTopics, NtfyAccountDto account)
    {
        var remote = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var subscription in account.Subscriptions)
        {
            if (string.IsNullOrWhiteSpace(subscription.Topic)) continue;
            if (!SameBaseUrl(subscription.BaseUrl, server.Url)) continue;
            remote.TryAdd(subscription.Topic, subscription.DisplayName);
        }

        var local = allTopics
            .Where(t => t.ServerId == server.Id && !string.IsNullOrWhiteSpace(t.Name))
            .ToList();
        var localNames = new HashSet<string>(local.Select(t => t.Name), StringComparer.Ordinal);

        var create = remote
            .Where(r => !localNames.Contains(r.Key))
            .Select(r => (r.Key, r.Value))
            .ToList();
        var rename = local
            .Where(t => remote.TryGetValue(t.Name, out var displayName)
                        && !string.Equals(t.DisplayName, displayName, StringComparison.Ordinal))
            .Select(t => (t.Name, remote[t.Name]))
            .ToList();
        var delete = local
            .Where(t => !remote.ContainsKey(t.Name))
            .Select(t => t.Name)
            .ToList();

        return new Plan(create, rename, delete);
    }

    private static bool SameBaseUrl(string? left, string? right)
    {
        var normalized = Normalize(left);
        return normalized.Length > 0 && string.Equals(normalized, Normalize(right), StringComparison.Ordinal);
    }

    private static string Normalize(string? value) =>
        (value ?? string.Empty).Trim().TrimEnd('/').ToLowerInvariant();
}
