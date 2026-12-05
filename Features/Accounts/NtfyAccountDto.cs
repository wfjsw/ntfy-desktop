using System.Text.Json.Serialization;

namespace NtfyDesktop.Features.Accounts;

// Shapes of the account endpoints ntfy web uses. The server stores exactly these three
// fields per subscription; everything else about a topic (sound, icon, group, filters)
// stays in the local settings file.
public sealed class NtfyAccountDto
{
    [JsonPropertyName("subscriptions")]
    public List<NtfySubscriptionDto> Subscriptions { get; set; } = new();
}

public sealed class NtfySubscriptionDto
{
    [JsonPropertyName("base_url")]
    public string BaseUrl { get; set; } = string.Empty;

    [JsonPropertyName("topic")]
    public string Topic { get; set; } = string.Empty;

    [JsonPropertyName("display_name")]
    public string? DisplayName { get; set; }
}
