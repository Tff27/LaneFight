using Steamworks;

namespace LaneFight.Steam.Tests;

public class SteamConnectionDiagnosticsTests
{
    [Fact]
    public void SameAccountHintExplainsTheLimitation()
    {
        Assert.Contains("same account", SteamConnectionDiagnostics.SameAccountHint);
        Assert.Contains("two Steam accounts", SteamConnectionDiagnostics.SameAccountHint);
    }

    [Fact]
    public void RendezvousFailureIncludesTheSameAccountHint()
    {
        string message = SteamConnectionDiagnostics.Describe(NetConnectionEnd.Misc_P2P_Rendezvous);

        Assert.Contains("rendezvous", message);
        Assert.Contains("same account", message);
    }

    [Theory]
    [InlineData(NetConnectionEnd.Local_OfflineMode, "offline")]
    [InlineData(NetConnectionEnd.Remote_Timeout, "timeout")]
    [InlineData(NetConnectionEnd.Remote_BadProtocolVersion, "protocol")]
    [InlineData(NetConnectionEnd.Misc_P2P_NAT_Firewall, "firewall")]
    [InlineData(NetConnectionEnd.Misc_NoRelaySessionsToClient, "relay")]
    public void KnownReasonsProduceActionableText(NetConnectionEnd reason, string expected)
    {
        Assert.Contains(expected, SteamConnectionDiagnostics.Describe(reason));
    }

    [Fact]
    public void UnknownReasonIncludesTheNumericCode()
    {
        string message = SteamConnectionDiagnostics.Describe((NetConnectionEnd)9876);

        Assert.Contains("9876", message);
    }
}
