using System.Net.Http;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using NtfyDesktop.Features.Settings;

namespace NtfyDesktop.Features.Accounts;

// The account endpoints ntfy web uses to keep the subscription list on the server:
// GET /v1/account returns the account (including subscriptions), and
// POST/PATCH/DELETE /v1/account/subscription maintain one entry, keyed by
// (base_url, topic). The server stores exactly those fields plus display_name; nothing
// else about a topic (sound, icon, group, filters) exists there.
public sealed class NtfyAccountApi : INtfyAccountApi
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };

    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    public async Task<NtfyAccountDto?> GetAccountAsync(ServerConfig server, CancellationToken ct)
    {
        using var request = BuildRequest(HttpMethod.Get, server, "/v1/account");
        using var response = await Http.SendAsync(request, ct);
        // 401/403: no usable credential or no account. 404: a server predating accounts.
        // Either way this server cannot sync and that is not worth surfacing.
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
            return null;
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        return await JsonSerializer.DeserializeAsync<NtfyAccountDto>(stream, cancellationToken: ct);
    }

    // 409 means the entry is already there, which is the state we want.
    public Task AddAsync(ServerConfig server, string topic, string? displayName, CancellationToken ct) =>
        SendSubscriptionAsync(HttpMethod.Post, server, topic, displayName, ct, HttpStatusCode.Conflict);

    public Task RenameAsync(ServerConfig server, string topic, string? displayName, CancellationToken ct) =>
        SendSubscriptionAsync(HttpMethod.Patch, server, topic, displayName, ct);

    // 404 means it is already gone, which is again the state we want.
    public async Task RemoveAsync(ServerConfig server, string topic, CancellationToken ct)
    {
        using var request = BuildRequest(HttpMethod.Delete, server, "/v1/account/subscription");
        request.Headers.TryAddWithoutValidation("X-BaseURL", server.Url);
        request.Headers.TryAddWithoutValidation("X-Topic", topic);
        using var response = await Http.SendAsync(request, ct);
        if (response.StatusCode is not HttpStatusCode.NotFound)
            response.EnsureSuccessStatusCode();
    }

    private static async Task SendSubscriptionAsync(
        HttpMethod method, ServerConfig server, string topic, string? displayName,
        CancellationToken ct, params HttpStatusCode[] tolerated)
    {
        using var request = BuildRequest(method, server, "/v1/account/subscription");
        var body = JsonSerializer.Serialize(new NtfySubscriptionDto
        {
            BaseUrl = server.Url,
            Topic = topic,
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? null : displayName,
        }, Json);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");

        using var response = await Http.SendAsync(request, ct);
        if (!tolerated.Contains(response.StatusCode))
            response.EnsureSuccessStatusCode();
    }

    private static HttpRequestMessage BuildRequest(HttpMethod method, ServerConfig server, string path)
    {
        var request = new HttpRequestMessage(method, server.Url.TrimEnd('/') + path);
        if (server.GetAuthorizationHeader() is { } authorization)
            request.Headers.TryAddWithoutValidation("Authorization", authorization);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return request;
    }
}
