using NtfyDesktop.Features.Accounts;
using NtfyDesktop.Features.Settings;
using NtfyDesktop.Features.Topics;

namespace NtfyDesktop.Tests.Accounts;

public class SubscriptionSyncQueueTests
{
    private sealed class FakeApi : INtfyAccountApi
    {
        public List<string> Calls { get; } = [];

        public Task<NtfyAccountDto?> GetAccountAsync(ServerConfig server, CancellationToken ct) =>
            Task.FromResult<NtfyAccountDto?>(null);

        public Task AddAsync(ServerConfig server, string topic, string? displayName, CancellationToken ct) =>
            Record($"add:{topic}:{displayName}");

        public Task RenameAsync(ServerConfig server, string topic, string? displayName, CancellationToken ct) =>
            Record($"rename:{topic}:{displayName}");

        public Task RemoveAsync(ServerConfig server, string topic, CancellationToken ct) =>
            Record($"remove:{topic}");

        private Task Record(string call)
        {
            lock (Calls) Calls.Add(call);
            return Task.CompletedTask;
        }
    }

    private static (AppSettings Settings, TopicSettings Topic) Arrange(bool credentials = true, bool sync = true)
    {
        var settings = new AppSettings();
        var server = new ServerConfig { Name = "S", Url = "https://ntfy.example.com", SyncSubscriptions = sync };
        if (credentials) server.SetAccessToken("token");
        settings.Servers.Add(server);

        var topic = new TopicSettings { ServerId = server.Id, Name = "backups", DisplayName = "Backups" };
        settings.Topics.Add(topic);
        return (settings, topic);
    }

    [Fact]
    public async Task Added_PushesAPost()
    {
        var (settings, topic) = Arrange();
        var api = new FakeApi();
        var queue = new SubscriptionSyncQueue(settings, api);

        queue.Added(topic);
        await queue.DrainAsync();

        Assert.Equal(["add:backups:Backups"], api.Calls);
    }

    [Fact]
    public async Task Updated_PushesAPatch()
    {
        var (settings, topic) = Arrange();
        var api = new FakeApi();
        var queue = new SubscriptionSyncQueue(settings, api);

        queue.Updated(topic);
        await queue.DrainAsync();

        Assert.Equal(["rename:backups:Backups"], api.Calls);
    }

    [Fact]
    public async Task Removed_PushesADelete()
    {
        var (settings, topic) = Arrange();
        var api = new FakeApi();
        var queue = new SubscriptionSyncQueue(settings, api);

        queue.Removed(topic);
        await queue.DrainAsync();

        Assert.Equal(["remove:backups"], api.Calls);
    }

    [Fact]
    public async Task Suppressed_SkipsThePush()
    {
        var (settings, topic) = Arrange();
        var api = new FakeApi();
        var queue = new SubscriptionSyncQueue(settings, api);

        queue.Suppress();
        queue.Added(topic);
        await queue.DrainAsync();
        Assert.Empty(api.Calls);

        // Resuming lets the next change through.
        queue.Resume();
        queue.Added(topic);
        await queue.DrainAsync();
        Assert.Single(api.Calls);
    }

    [Fact]
    public async Task WithoutCredentials_SkipsThePush()
    {
        var (settings, topic) = Arrange(credentials: false);
        var api = new FakeApi();
        var queue = new SubscriptionSyncQueue(settings, api);

        queue.Added(topic);
        await queue.DrainAsync();

        Assert.Empty(api.Calls);
    }

    [Fact]
    public async Task WithSyncDisabled_SkipsThePush()
    {
        var (settings, topic) = Arrange(sync: false);
        var api = new FakeApi();
        var queue = new SubscriptionSyncQueue(settings, api);

        queue.Added(topic);
        await queue.DrainAsync();

        Assert.Empty(api.Calls);
    }
}
