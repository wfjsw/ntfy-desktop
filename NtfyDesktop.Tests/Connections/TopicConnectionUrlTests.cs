using NtfyDesktop.Features.Connections;

namespace NtfyDesktop.Tests.Connections;

// The subscribe path once emitted `/json??since=…` here (query already carried its `?`),
// so the server saw a parameter named `?since` and every replay on the HTTP transport was
// silently dropped. Exactly one `?` is always present, and only when there is a query.
public class TopicConnectionUrlTests
{
    [Fact]
    public void StreamPath_PollAndSince_JoinsWithAmpersand()
    {
        Assert.Equal("/t/json?poll=1&since=42", TopicConnection.StreamPath("t", "42", poll: true));
    }

    [Fact]
    public void StreamPath_SinceOnly_UsesASingleQuestionMark()
    {
        Assert.Equal("/t/json?since=42", TopicConnection.StreamPath("t", "42", poll: false));
    }

    [Fact]
    public void StreamPath_PollOnly_HasNoSince()
    {
        Assert.Equal("/t/json?poll=1", TopicConnection.StreamPath("t", null, poll: true));
    }

    [Fact]
    public void StreamPath_NoQuery_EndsAtTheEndpoint()
    {
        Assert.Equal("/t/json", TopicConnection.StreamPath("t", null, poll: false));
    }
}
