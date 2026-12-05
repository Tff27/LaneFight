using System;
using System.Globalization;

namespace LaneFight.Steam
{
    /// <summary>
    /// Pure formatting and parsing for Steam lobby metadata. Keeping this separate
    /// from <see cref="SteamLobby"/> makes the wire-facing rules testable without a
    /// running Steam client.
    /// </summary>
    public static class LobbyMetadata
    {
        public static string FormatProtocol(int protocolVersion)
        {
            if (protocolVersion < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(protocolVersion));
            }

            return protocolVersion.ToString(CultureInfo.InvariantCulture);
        }

        public static bool TryParseProtocol(string? value, out int protocolVersion)
        {
            protocolVersion = 0;
            return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out protocolVersion)
                && protocolVersion >= 0;
        }

        public static string FormatSteamId(ulong steamId)
        {
            if (steamId == 0)
            {
                throw new ArgumentOutOfRangeException(nameof(steamId));
            }

            return steamId.ToString(CultureInfo.InvariantCulture);
        }

        public static bool TryParseSteamId(string? value, out ulong steamId)
        {
            steamId = 0;
            return ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out steamId)
                && steamId != 0;
        }
    }
}
