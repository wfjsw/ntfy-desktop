using NtfyDesktop.Features.Accounts;
using NtfyDesktop.Features.Settings;
using NtfyDesktop.Features.Topics;

namespace NtfyDesktop.Tests.Accounts;

public class SubscriptionMergeTests
{
    private static ServerConfig Server(string url = "https://ntfy.example.com") =>
        new() { Id = Guid.NewGuid(), Url = url };

    private static NtfyAccountDto Remote(params (string BaseUrl, string Topic, string? DisplayName)[] entries) =>
        new()
        {
            Subscriptions = entries
                .Select(e => new NtfySubscriptionDto { BaseUrl = e.BaseUrl, Topic = e.Topic, DisplayName = e.DisplayName })
                .ToList(),
        };

    private static TopicSettings Local(ServerConfig server, string name, string? displayName = null) =>
        new() { ServerId = server.Id, Name = name, DisplayName = displayName };

    [Fact]
    public void RemoteOnlyTopic_IsCreated()
    {
        var server = Server();

        var plan = SubscriptionMerge.Build(server, [],
            Remote(("https://ntfy.example.com", "backups", "Backups")));

        var created = Assert.Single(plan.Create);
        Assert.Equal("backups", created.Topic);
        Assert.Equal("Backups", created.DisplayName);
        Assert.Empty(plan.Rename);
        Assert.Empty(plan.Delete);
    }

    [Fact]
    public void LocalOnlyTopic_IsDeleted()
    {
        var server = Server();

        var plan = SubscriptionMerge.Build(server, [Local(server, "old-topic")], Remote());

        Assert.Equal("old-topic", Assert.Single(plan.Delete));
        Assert.Empty(plan.Create);
    }

    [Fact]
    public void DifferingDisplayName_IsRenamed()
    {
        var server = Server();

        var plan = SubscriptionMerge.Build(server, [Local(server, "backups", "Old label")],
            Remote(("https://ntfy.example.com", "backups", "New label")));

        var renamed = Assert.Single(plan.Rename);
        Assert.Equal("backups", renamed.Topic);
        Assert.Equal("New label", renamed.DisplayName);
        Assert.Empty(plan.Create);
        Assert.Empty(plan.Delete);
    }

    [Fact]
    public void ClearedRemoteDisplayName_IsRenamedToNull()
    {
        var server = Server();

        var plan = SubscriptionMerge.Build(server, [Local(server, "backups", "Label")],
            Remote(("https://ntfy.example.com", "backups", null)));

        Assert.Null(Assert.Single(plan.Rename).DisplayName);
    }

    [Fact]
    public void OtherServersEntries_AreIgnored()
    {
        var server = Server("https://mine.example.com");

        var plan = SubscriptionMerge.Build(server, [],
            Remote(("https://other.example.com", "elsewhere", null)));

        Assert.Empty(plan.Create);
        Assert.Empty(plan.Delete);
    }

    [Fact]
    public void BaseUrlMatch_IgnoresTrailingSlashAndCase()
    {
        var server = Server("https://Ntfy.Example.com/");

        var plan = SubscriptionMerge.Build(server, [],
            Remote(("https://ntfy.example.com", "backups", null)));

        Assert.Single(plan.Create);
    }

    [Fact]
    public void IdenticalLists_ProduceNoOperations()
    {
        var server = Server();
        var local = Local(server, "backups", "Backups");

        var plan = SubscriptionMerge.Build(server, [local],
            Remote(("https://ntfy.example.com", "backups", "Backups")));

        Assert.Empty(plan.Create);
        Assert.Empty(plan.Rename);
        Assert.Empty(plan.Delete);
    }

    [Fact]
    public void BlankTopicNames_AreSkippedAndDoNotGetDeleted()
    {
        var server = Server();
        var unnamed = Local(server, "  ");

        var plan = SubscriptionMerge.Build(server, [unnamed],
            Remote(("https://ntfy.example.com", "", null)));

        Assert.Empty(plan.Create);
        Assert.Empty(plan.Delete);
    }
}
