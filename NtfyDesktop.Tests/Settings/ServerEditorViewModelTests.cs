using NtfyDesktop.Domain;
using NtfyDesktop.Features.Settings;
using NtfyDesktop.Features.Settings.Dialogs;

namespace NtfyDesktop.Tests.Settings;

public class ServerEditorViewModelTests
{
    [Fact]
    public void RoundTrip_KeepsDefaultTransportAndSync()
    {
        var source = new ServerConfig
        {
            Name = "S",
            Url = "https://ntfy.example.com",
            DefaultTransport = TopicTransport.Polling,
            SyncSubscriptions = true,
        };
        source.SetAccessToken("token");

        var saved = ServerEditorViewModel.FromServer(source).ToServer();

        Assert.Equal(TopicTransport.Polling, saved.DefaultTransport);
        Assert.True(saved.SyncSubscriptions);
    }

    [Fact]
    public void WithoutCredentials_SyncIsClearedOnSave()
    {
        var source = new ServerConfig
        {
            Name = "S",
            Url = "https://ntfy.example.com",
            SyncSubscriptions = true,
        };

        // No token, no password: the account cannot be reached, so the flag is dropped.
        Assert.False(ServerEditorViewModel.FromServer(source).ToServer().SyncSubscriptions);
    }

    [Fact]
    public void NewServer_DefaultsToWebSocketAndSyncOn()
    {
        var viewModel = ServerEditorViewModel.FromServer(null);

        Assert.Equal(TopicTransport.WebSocket, viewModel.DefaultTransport);
        Assert.True(viewModel.SyncSubscriptions);
    }
}

public class ServerRowVmTests
{
    [Fact]
    public void Summary_ShowsProtocolAndSyncState()
    {
        var server = new ServerConfig { Url = "https://ntfy.example.com", DefaultTransport = TopicTransport.Polling };
        server.SetAccessToken("token");

        var row = new NtfyDesktop.Features.Settings.ServerRowVm(server, IsDefault: false);

        Assert.Equal("https://ntfy.example.com · Polling · syncing", row.Summary);
    }

    [Fact]
    public void Summary_SaysNoSyncWithoutCredentials()
    {
        var server = new ServerConfig { Url = "https://ntfy.example.com" };

        var row = new NtfyDesktop.Features.Settings.ServerRowVm(server, IsDefault: false);

        Assert.EndsWith("· WebSocket · no account sync", row.Summary);
    }
}
