using System.Globalization;
using NtfyDesktop.Features.Connections;

namespace NtfyDesktop.Tests.Connections;

public class TopicConnectionCatchUpTests
{
    // The cursor a brand-new topic is seeded with (ConnectionManager) and the fallback
    // `since` share one definition, so asserting the unix helper covers both.
    [Fact]
    public void DefaultCatchUpUnix_IsATimestampAboutTwelveHoursBack()
    {
        var expected = DateTimeOffset.UtcNow.AddHours(-12).ToUnixTimeSeconds();

        Assert.InRange(TopicConnection.DefaultCatchUpUnix(), expected - 120, expected + 120);
    }

    [Fact]
    public void DefaultCatchUpSince_IsTheSameWindowAsASecondsString()
    {
        var since = TopicConnection.DefaultCatchUpSince();

        Assert.True(long.TryParse(since, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value));
        Assert.InRange(value, TopicConnection.DefaultCatchUpUnix() - 2, TopicConnection.DefaultCatchUpUnix() + 2);
    }
}
