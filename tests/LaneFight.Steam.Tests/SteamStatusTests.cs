using LaneFight.Steam;

namespace LaneFight.Steam.Tests;

public class SteamStatusTests
{
    [Theory]
    [InlineData("Ping:0ms", 0)]
    [InlineData("Ping: 23ms", 23)]
    [InlineData("End-to-end connection: connected | Ping:145ms Max latency variance: ???ms", 145)]
    [InlineData("Ping:999ms", 999)]
    public void PingIsParsed(string status, int expected)
    {
        Assert.True(SteamStatus.TryParsePing(status, out int milliseconds));
        Assert.Equal(expected, milliseconds);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("no ping here")]
    [InlineData("Ping: ???ms")]
    [InlineData("Ping:12")]
    [InlineData("Ping:ms")]
    public void MissingPingIsRejected(string? status)
    {
        Assert.False(SteamStatus.TryParsePing(status, out _));
    }
}
