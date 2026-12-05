namespace LaneFight.Steam
{
    /// <summary>
    /// Constants shared by the Steam lobby and SDR transport. App ID 480 is
    /// Valve's public Spacewar test app, used for all development.
    /// </summary>
    public static class SteamApp
    {
        public const uint DevelopmentAppId = 480;

        public const int DefaultVirtualPort = 0;

        public const int DefaultMaxMembers = 10;

        public const string ProtocolKey = "lanefight.protocol";

        public const string HostKey = "lanefight.host";

        public const string NameKey = "lanefight.name";
    }
}
