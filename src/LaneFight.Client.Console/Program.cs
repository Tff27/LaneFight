using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using LaneFight.Core.Math;
using LaneFight.Core.Simulation;
using LaneFight.Core.Snapshots;
using LaneFight.Host.Network;
using LaneFight.Net.Transport;

namespace LaneFight.Client
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            if (args.Length < 2 || !string.Equals(args[0], "--connect", StringComparison.OrdinalIgnoreCase))
            {
                PrintUsage();
                return 1;
            }

            if (!TryParseEndpoint(args[1], out string host, out int port))
            {
                Console.Error.WriteLine("Invalid endpoint '" + args[1] + "'. Expected host:port.");
                return 1;
            }

            double seconds = ParseSeconds(args, 10.0);

            using LiteNetLibTransport transport = new LiteNetLibTransport();
            transport.Connect(host, port);

            using NetworkMatchClient client = new NetworkMatchClient(transport);
            Console.WriteLine(
                "Connecting to " + host + ":" + port
                + " for " + seconds.ToString("0.#", CultureInfo.InvariantCulture) + "s...");

            Stopwatch clock = Stopwatch.StartNew();
            double nextInputAt = 0;
            int lastReportedTick = -1;
            bool reportedWaiting = false;

            while (clock.Elapsed.TotalSeconds < seconds)
            {
                client.Poll();
                double now = clock.Elapsed.TotalSeconds;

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
                    Console.WriteLine("tick " + client.Tick + " " + DescribeHero(client.LatestSnapshot, client.PlayerId));
                }

                Thread.Sleep(5);
            }

            if (!client.IsAssigned || client.LatestSnapshot == null)
            {
                Console.Error.WriteLine("Never received a player slot or snapshot.");
                return 1;
            }

            Console.WriteLine(
                "LaneFight client OK — player " + client.PlayerId
                + ", tick " + client.LatestSnapshot.Tick
                + ", snapshots " + client.SnapshotsReceived);
            return 0;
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
            Console.Error.WriteLine("Usage: LaneFight.Client.Console --connect <host:port> [--seconds N]");
        }
    }
}
