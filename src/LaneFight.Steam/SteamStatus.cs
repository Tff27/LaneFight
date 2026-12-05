using System;
using System.Globalization;

namespace LaneFight.Steam
{
    /// <summary>
    /// Parses the pieces of Steam's detailed connection status that the console
    /// tools display. Facepunch does not expose a typed ping value, so the status
    /// text is the supported source for M2.
    /// </summary>
    public static class SteamStatus
    {
        private const string PingMarker = "Ping:";

        public static bool TryParsePing(string? status, out int milliseconds)
        {
            milliseconds = 0;

            if (string.IsNullOrEmpty(status))
            {
                return false;
            }

            int marker = status!.IndexOf(PingMarker, StringComparison.Ordinal);
            if (marker < 0)
            {
                return false;
            }

            int cursor = marker + PingMarker.Length;
            while (cursor < status.Length && status[cursor] == ' ')
            {
                cursor++;
            }

            int start = cursor;
            while (cursor < status.Length && status[cursor] >= '0' && status[cursor] <= '9')
            {
                cursor++;
            }

            if (cursor == start || cursor >= status.Length || status[cursor] != 'm')
            {
                return false;
            }

            return int.TryParse(
                status.Substring(start, cursor - start),
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out milliseconds);
        }
    }
}
