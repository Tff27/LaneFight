using System;
using System.Diagnostics;
using System.Threading;
using LaneFight.Core.Math;
using LaneFight.Core.Simulation;
using LaneFight.Host;
using LaneFight.Host.Network;
using LaneFight.Net.Transport;
using LaneFight.Steam;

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
                case "--steam-host":
                    return RunSteamHost(args);
                case "--steam-loopback":
                    return RunSteamLoopback(args);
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
                "LaneFight M0 host OK - tick " + host.Match.Tick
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
            Console.WriteLine(
                "LaneFight host listening on UDP " + port
                + " (seed 0x" + seed.ToString("X8") + ", " + host.Match.Heroes.Count + " heroes). Ctrl+C to stop.");

            return RunHostLoop(host);
        }

        private static int RunSteamHost(string[] args)
        {
            int maxMembers = ParseIntOption(args, "--max-players", SteamApp.DefaultMaxMembers);
            string lobbyName = FindOption(args, "--lobby-name") ?? "LaneFight";
            uint seed = ParseUIntOption(args, "--seed", DefaultSeed);

            try
            {
                using SteamSession session = SteamSession.Initialize();
                Console.WriteLine("Steam user " + session.LocalName + " (" + session.LocalSteamId + ").");

                using SteamLobby lobby = session.CreateLobby(maxMembers, lobbyName);
                Console.WriteLine(
                    "Steam lobby " + lobby.Id + " created. Client command:"
                    + " --steam-join " + lobby.Id);

                using SteamSdrTransport transport = SteamSdrTransport.CreateHost(session);
                using NetworkMatchHost host = new NetworkMatchHost(transport, new MatchConfig(), seed);
                Console.WriteLine(
                    "LaneFight Steam host ready (seed 0x" + seed.ToString("X8")
                    + ", " + host.Match.Heroes.Count + " heroes). Ctrl+C to stop.");

                return RunHostLoop(host);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Steam host failed: " + ex.Message);
                return 1;
            }
        }

        private static int RunHostLoop(NetworkMatchHost host)
        {
            using ManualResetEventSlim stop = new ManualResetEventSlim(false);
            Console.CancelKeyPress += (sender, eventArgs) =>
            {
                eventArgs.Cancel = true;
                stop.Set();
            };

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
                        + ", " + DescribePing(host)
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

        private static string DescribePing(NetworkMatchHost host)
        {
            int highest = -1;
            for (int i = 0; i < host.Peers.Count; i++)
            {
                if (host.TryGetRoundTripMilliseconds(host.Peers[i], out int milliseconds)
                    && milliseconds > highest)
                {
                    highest = milliseconds;
                }
            }

            return highest >= 0 ? "rtt " + highest + "ms" : "rtt -";
        }

        private static int RunLoopback(string[] args)
        {
            int ticks = ParseIntOption(args, "--ticks", 300);
            LoopbackTransport.CreatePair(out LoopbackTransport hostTransport, out LoopbackTransport clientTransport);

            using NetworkMatchHost host = new NetworkMatchHost(hostTransport, new MatchConfig(), DefaultSeed);
            using NetworkMatchClient client = new NetworkMatchClient(clientTransport);
            clientTransport.Connect();

            return RunLoopbackMatch(host, client, ticks, "LaneFight loopback");
        }

        private static int RunSteamLoopback(string[] args)
        {
            int ticks = ParseIntOption(args, "--ticks", 300);

            try
            {
                using SteamSession session = SteamSession.Initialize();
                Console.WriteLine("Steam user " + session.LocalName + " (" + session.LocalSteamId + ").");

                // Both endpoints share one SteamID, so this only works in-process.
                // Cross-process testing needs two Steam accounts or two machines.
                using SteamSdrTransport hostTransport = SteamSdrTransport.CreateHost(session);
                using SteamSdrTransport clientTransport = SteamSdrTransport.CreateClient(
                    session,
                    session.LocalSteamId);

                using NetworkMatchHost host = new NetworkMatchHost(hostTransport, new MatchConfig(), DefaultSeed);
                using NetworkMatchClient client = new NetworkMatchClient(clientTransport);
                return RunLoopbackMatch(host, client, ticks, "LaneFight Steam loopback");
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Steam loopback failed: " + ex.Message);
                return 1;
            }
        }

        private static int RunLoopbackMatch(
            NetworkMatchHost host,
            NetworkMatchClient client,
            int ticks,
            string label)
        {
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
                Console.Error.WriteLine(label + " client never received a snapshot.");
                return 1;
            }

            Console.WriteLine(
                label + " OK - player " + client.PlayerId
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
            Console.Error.WriteLine("  LaneFight.Server --steam-host [--max-players N] [--lobby-name NAME]");
            Console.Error.WriteLine("                                      Host a Steam lobby and SDR match.");
            Console.Error.WriteLine("  LaneFight.Server --steam-loopback [--ticks N]");
            Console.Error.WriteLine("                                      Run a Steam host and client in-process.");
            Console.Error.WriteLine("  LaneFight.Server --loopback [--ticks N]  Run host and client in-process.");
        }
    }
}
