using System;
using LaneFight.Steam;

namespace LaneFight.Steam.Tests;

public class LobbyMetadataTests
{
    [Theory]
    [InlineData(0, "0")]
    [InlineData(1, "1")]
    [InlineData(42, "42")]
    public void ProtocolRoundTrips(int version, string expected)
    {
        string formatted = LobbyMetadata.FormatProtocol(version);

        Assert.Equal(expected, formatted);
        Assert.True(LobbyMetadata.TryParseProtocol(formatted, out int parsed));
        Assert.Equal(version, parsed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("abc")]
    public void InvalidProtocolIsRejected(string? value)
    {
        Assert.False(LobbyMetadata.TryParseProtocol(value, out _));
    }

    [Fact]
    public void SteamIdRoundTrips()
    {
        const ulong steamId = 76561198006135962;

        string formatted = LobbyMetadata.FormatSteamId(steamId);

        Assert.Equal("76561198006135962", formatted);
        Assert.True(LobbyMetadata.TryParseSteamId(formatted, out ulong parsed));
        Assert.Equal(steamId, parsed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("steamid")]
    public void InvalidSteamIdIsRejected(string? value)
    {
        Assert.False(LobbyMetadata.TryParseSteamId(value, out _));
    }

    [Fact]
    public void FormattingRejectsOutOfRangeValues()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => LobbyMetadata.FormatProtocol(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => LobbyMetadata.FormatSteamId(0));
    }
}
