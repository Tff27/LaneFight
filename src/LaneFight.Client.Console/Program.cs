using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using LaneFight.Core.Math;
using LaneFight.Core.Simulation;
using LaneFight.Core.Snapshots;
using LaneFight.Host.Network;
using LaneFight.Net;
using LaneFight.Net.Transport;
using LaneFight.Steam;

namespace LaneFight.Client
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            if (args.Length == 0)
            {
                PrintUsage();
                return 1;
            }

            if (string.Equals(args[0], "--connect", StringComparison.OrdinalIgnoreCase))
            {
                return RunUdp(args);
            }

            if (string.Equals(args[0], "--steam-join", StringComparison.OrdinalIgnoreCase))
            {
                return RunSteam(args);
            }

            PrintUsage();
            return 1;
        }

        private static int RunUdp(string[] args)
        {
            if (args.Length < 2 || !TryParseEndpoint(args[1], out string host, out int port))
            {
                Console.Error.WriteLine("Invalid endpoint. Expected host:port.");
                return 1;
            }

            double seconds = ParseSeconds(args, 10.0);

            using LiteNetLibTransport transport = new LiteNetLibTransport();
            transport.Connect(host, port);

            using NetworkMatchClient client = new NetworkMatchClient(transport);
            return RunClientLoop(client, transport, host + ":" + port, seconds);
        }

        private static int RunSteam(string[] args)
        {
            if (args.Length < 2
                || !ulong.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out ulong lobbyId)
                || lobbyId == 0)
            {
                Console.Error.WriteLine("Invalid Steam lobby id.");
                return 1;
            }

            double seconds = ParseSeconds(args, 20.0);

            try
            {
                using SteamSession session = SteamSession.Initialize();
                Console.WriteLine("Steam user " + session.LocalName + " (" + session.LocalSteamId + ").");

                using SteamLobby lobby = session.JoinLobby(lobbyId);
                if (lobby.ProtocolVersion != Protocol.Version)
                {
                    Console.Error.WriteLine(
                        "Lobby protocol " + lobby.ProtocolVersion
                        + " does not match client protocol " + Protocol.Version + ".");
                    return 1;
                }

                if (!lobby.TryGetHostId(out ulong hostId))
                {
                    hostId = lobby.OwnerId;
                }

                using SteamSdrTransport transport = SteamSdrTransport.CreateClient(session, hostId);
                using NetworkMatchClient client = new NetworkMatchClient(transport);
                return RunClientLoop(client, transport, "Steam lobby " + lobbyId + " (host " + hostId + ")", seconds);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Steam client failed: " + ex.Message);
                return 1;
            }
        }

        private static int RunClientLoop(
            NetworkMatchClient client,
            ITransport transport,
            string target,
            double seconds)
        {
            Console.WriteLine(
                "Connecting to " + target
                + " for " + seconds.ToString("0.#", CultureInfo.InvariantCulture) + "s...");

            Stopwatch clock = Stopwatch.StartNew();
            double nextInputAt = 0;
            int lastReportedTick = -1;
            bool reportedWaiting = false;
            string? reportedFailure = null;

            while (clock.Elapsed.TotalSeconds < seconds)
            {
                client.Poll();
                double now = clock.Elapsed.TotalSeconds;

                if (transport is SteamSdrTransport steam
                    && steam.ConnectionFailure is string failure
                    && !string.Equals(failure, reportedFailure, StringComparison.Ordinal))
                {
                    reportedFailure = failure;
                    Console.Error.WriteLine("Steam SDR connection failed: " + failure);

                    // A failure before the first Welcome will never recover on its
                    // own; stop instead of waiting out the timeout.
                    if (!steam.IsConnected && !client.IsAssigned)
                    {
                        return 1;
                    }
                }

                if (!client.IsAssigned)
                {
                    if (!reportedWaiting && now > 2.0)
                    {
                        reportedWaiting = true;
                        Console.WriteLine("Waiting for a Welcome from the host...");
                    }

                    Thread.Sleep(10);
                    continue;
                }

                if (now >= nextInputAt)
                {
                    float angle = client.Tick * 0.05f;
                    InputButtons buttons = client.Tick % 45 == 0 ? InputButtons.BasicAttack : InputButtons.None;
                    client.SendInput(new Vec2(MathF.Cos(angle), MathF.Sin(angle)), buttons);
                    nextInputAt = now + (1.0 / Match.TickRate);
                }

                if (client.Tick != lastReportedTick && client.Tick % Match.TickRate == 0 && client.LatestSnapshot != null)
                {
                    lastReportedTick = client.Tick;
                    Console.WriteLine(
                        "tick " + client.Tick + " " + DescribeHero(client.LatestSnapshot, client.PlayerId)
                        + DescribePing(client, transport));
                }

                Thread.Sleep(5);
            }

            if (!client.IsAssigned || client.LatestSnapshot == null)
            {
                Console.Error.WriteLine("Never received a player slot or snapshot.");
                return 1;
            }

            Console.WriteLine(
                "LaneFight client OK - player " + client.PlayerId
                + ", tick " + client.LatestSnapshot.Tick
                + ", snapshots " + client.SnapshotsReceived
                + DescribePing(client, transport));
            return 0;
        }

        private static string DescribePing(NetworkMatchClient client, ITransport transport)
        {
            if (client.TryGetServerPeer(out PeerId peer)
                && transport is IPeerMetrics metrics
                && metrics.TryGetRoundTripMilliseconds(peer, out int milliseconds))
            {
                return " rtt " + milliseconds + "ms";
            }

            return string.Empty;
        }

        private static string DescribeHero(MatchSnapshot snapshot, int playerId)
        {
            for (int i = 0; i < snapshot.Heroes.Length; i++)
            {
                HeroSnapshot hero = snapshot.Heroes[i];
                if (hero.Id != playerId)
                {
                    continue;
                }

                return "hero " + hero.Id
                    + " pos (" + hero.Position.X.ToString("0.00", CultureInfo.InvariantCulture)
                    + ", " + hero.Position.Y.ToString("0.00", CultureInfo.InvariantCulture) + ")"
                    + " hp " + hero.Health.ToString("0", CultureInfo.InvariantCulture);
            }

            return "hero " + playerId + " not in snapshot";
        }

        private static bool TryParseEndpoint(string value, out string host, out int port)
        {
            host = string.Empty;
            port = 0;

            int separator = value.LastIndexOf(':');
            if (separator <= 0 || separator == value.Length - 1)
            {
                return false;
            }

            host = value.Substring(0, separator);
            return int.TryParse(value.Substring(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out port)
                && port > 0 && port <= 65535;
        }

        private static double ParseSeconds(string[] args, double fallback)
        {
            for (int i = 1; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "--seconds", StringComparison.OrdinalIgnoreCase)
                    && double.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds)
                    && seconds > 0)
                {
                    return seconds;
                }
            }

            return fallback;
        }

        private static void PrintUsage()
        {
            Console.Error.WriteLine("Usage:");
            Console.Error.WriteLine("  LaneFight.Client.Console --connect <host:port> [--seconds N]");
            Console.Error.WriteLine("  LaneFight.Client.Console --steam-join <lobbyId> [--seconds N]");
        }
    }
}
