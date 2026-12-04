using System;
using System.Diagnostics;
using System.Threading;
using LaneFight.Core.Math;
using LaneFight.Core.Simulation;
using LaneFight.Host;
using LaneFight.Host.Network;
using LaneFight.Net.Transport;

namespace LaneFight.Server
{
    internal static class Program
    {
        private const int DefaultPort = 7777;
        private const uint DefaultSeed = 0x1A2B3C4Du;

        private static int Main(string[] args)
        {
            if (args.Length == 0)
            {
                RunSmoke();
                return 0;
            }

            switch (args[0])
            {
                case "--host":
                    return RunHost(args);
                case "--loopback":
                    return RunLoopback(args);
                default:
                    PrintUsage();
                    return 1;
            }
        }

        private static void RunSmoke()
        {
            MatchHost host = new MatchHost(new MatchConfig(), DefaultSeed);
            for (int i = 0; i < 10; i++)
            {
                host.AdvanceIdle();
            }

            Console.WriteLine(
                "LaneFight M0 host OK — tick " + host.Match.Tick
                + ", heroes " + host.Match.Heroes.Count
                + ", hash 0x" + host.Match.ComputeStateHash().ToString("X16"));
        }

        private static int RunHost(string[] args)
        {
            int port = ParseIntOption(args, "--port", DefaultPort);
            uint seed = ParseUIntOption(args, "--seed", DefaultSeed);

            using LiteNetLibTransport transport = new LiteNetLibTransport();
            try
            {
                transport.StartServer(port);
            }
            catch (InvalidOperationException ex)
            {
                Console.Error.WriteLine("Could not start host: " + ex.Message);
                return 1;
            }

            using NetworkMatchHost host = new NetworkMatchHost(transport, new MatchConfig(), seed);
            using ManualResetEventSlim stop = new ManualResetEventSlim(false);
            Console.CancelKeyPress += (sender, eventArgs) =>
            {
                eventArgs.Cancel = true;
                stop.Set();
            };

            Console.WriteLine(
                "LaneFight host listening on UDP " + port
                + " (seed 0x" + seed.ToString("X8") + ", " + host.Match.Heroes.Count + " heroes). Ctrl+C to stop.");

            Stopwatch clock = Stopwatch.StartNew();
            long nextTickMilliseconds = 0;
            int lastLoggedTick = -1;

            while (!stop.IsSet)
            {
                host.Tick();

                if (host.Match.Tick - lastLoggedTick >= Match.TickRate)
                {
                    lastLoggedTick = host.Match.Tick;
                    Console.WriteLine(
                        "tick " + host.Match.Tick
                        + ", players " + host.ConnectedPlayers
                        + ", hash 0x" + host.Match.ComputeStateHash().ToString("X16"));
                }

                nextTickMilliseconds += 1000 / Match.TickRate;
                long remaining = nextTickMilliseconds - clock.ElapsedMilliseconds;
                if (remaining > 0)
                {
                    Thread.Sleep((int)remaining);
                }
            }

            Console.WriteLine("Host stopped at tick " + host.Match.Tick + ".");
            return 0;
        }

        private static int RunLoopback(string[] args)
        {
            int ticks = ParseIntOption(args, "--ticks", 300);
            LoopbackTransport.CreatePair(out LoopbackTransport hostTransport, out LoopbackTransport clientTransport);

            using NetworkMatchHost host = new NetworkMatchHost(hostTransport, new MatchConfig(), DefaultSeed);
            using NetworkMatchClient client = new NetworkMatchClient(clientTransport);
            clientTransport.Connect();

            for (int i = 0; i < ticks; i++)
            {
                client.Poll();

                if (client.IsAssigned)
                {
                    float angle = client.Tick * 0.05f;
                    InputButtons buttons = client.Tick % 30 == 0 ? InputButtons.BasicAttack : InputButtons.None;
                    client.SendInput(new Vec2(MathF.Cos(angle), MathF.Sin(angle)), buttons);
                }

                host.Tick();
                client.Poll();
            }

            if (!client.IsAssigned || client.LatestSnapshot == null)
            {
                Console.Error.WriteLine("Loopback client never received a snapshot.");
                return 1;
            }

            Console.WriteLine(
                "LaneFight loopback OK — player " + client.PlayerId
                + ", tick " + client.LatestSnapshot.Tick
                + ", snapshots " + client.SnapshotsReceived
                + ", host hash 0x" + host.Match.ComputeStateHash().ToString("X16"));
            return 0;
        }

        private static int ParseIntOption(string[] args, string name, int fallback)
        {
            string? raw = FindOption(args, name);
            return raw == null ? fallback : int.Parse(raw);
        }

        private static uint ParseUIntOption(string[] args, string name, uint fallback)
        {
            string? raw = FindOption(args, name);
            return raw == null ? fallback : uint.Parse(raw);
        }

        private static string? FindOption(string[] args, string name)
        {
            for (int i = 1; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                {
                    return args[i + 1];
                }
            }

            return null;
        }

        private static void PrintUsage()
        {
            Console.Error.WriteLine("Usage:");
            Console.Error.WriteLine("  LaneFight.Server                    Run the headless smoke test.");
            Console.Error.WriteLine("  LaneFight.Server --host [--port N]  Host a UDP match.");
            Console.Error.WriteLine("  LaneFight.Server --loopback [--ticks N]  Run host and client in-process.");
        }
    }
}
