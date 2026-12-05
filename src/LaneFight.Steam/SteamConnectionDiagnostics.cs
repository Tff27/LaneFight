using Steamworks;

namespace LaneFight.Steam
{
    /// <summary>
    /// Turns Steam's numeric connection-end reasons into actionable text. Steam
    /// reports most SDR failures as a bare <see cref="NetConnectionEnd"/>, which is
    /// not obvious to a player or a developer running the console tools.
    /// </summary>
    public static class SteamConnectionDiagnostics
    {
        /// <summary>
        /// Explanation shown when Steam refuses a P2P connection before it starts.
        /// This is the common single-account development case.
        /// </summary>
        public const string SameAccountHint =
            "Steam rejects P2P connections between two processes signed in as the same "
            + "account. Use two Steam accounts (or two machines), or run the in-process "
            + "--steam-loopback smoke mode.";

        public static string Describe(NetConnectionEnd reason)
        {
            switch (reason)
            {
                case NetConnectionEnd.Local_OfflineMode:
                    return "Steam is in offline mode. Sign in to Steam and retry.";
                case NetConnectionEnd.Local_ManyRelayConnectivity:
                    return "Steam could not find a working relay. Check Steam connectivity and retry.";
                case NetConnectionEnd.Local_HostedServerPrimaryRelay:
                    return "The host's primary relay is unavailable.";
                case NetConnectionEnd.Local_NetworkConfig:
                    return "The local network configuration blocked the connection.";
                case NetConnectionEnd.Local_Rights:
                    return "Steam denied the connection (account or app entitlement).";
                case NetConnectionEnd.Local_P2P_ICE_NoPublicAddresses:
                case NetConnectionEnd.Remote_P2P_ICE_NoPublicAddresses:
                    return "No usable public address was found for P2P. Check the network or retry.";
                case NetConnectionEnd.Remote_Timeout:
                case NetConnectionEnd.Misc_Timeout:
                    return "The remote peer did not respond (timeout).";
                case NetConnectionEnd.Remote_BadCrypt:
                    return "The remote peer rejected the connection encryption.";
                case NetConnectionEnd.Remote_BadCert:
                    return "The remote peer presented an invalid certificate.";
                case NetConnectionEnd.Remote_BadProtocolVersion:
                    return "The remote peer speaks an incompatible networking protocol.";
                case NetConnectionEnd.Misc_SteamConnectivity:
                    return "Steam connectivity failed. Make sure Steam is online and retry.";
                case NetConnectionEnd.Misc_NoRelaySessionsToClient:
                    return "Steam has no relay session for this client. Retry after a moment.";
                case NetConnectionEnd.Misc_P2P_Rendezvous:
                    return "Steam P2P rendezvous failed. " + SameAccountHint;
                case NetConnectionEnd.Misc_P2P_NAT_Firewall:
                    return "P2P was blocked by NAT or a firewall. Retry, or use a different network.";
                case NetConnectionEnd.Misc_PeerSentNoConnection:
                    return "The peer closed the connection.";
                case NetConnectionEnd.App_Generic:
                    return "The application closed the connection.";
                case NetConnectionEnd.Invalid:
                    return "The connection closed without a reported reason.";
                default:
                    return "The connection closed (Steam reason " + (int)reason + ").";
            }
        }
    }
}
