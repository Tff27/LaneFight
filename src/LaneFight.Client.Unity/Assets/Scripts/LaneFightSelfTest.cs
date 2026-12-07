using System;
using LaneFight.Core.Math;
using LaneFight.Core.Simulation;
using LaneFight.Host.Network;
using LaneFight.Net.Transport;
using UnityEngine;

namespace LaneFight.UnityClient
{
    /// <summary>
    /// Headless smoke test for the player build. It proves the shared assemblies
    /// load inside Unity and that the authoritative host/client loop exchanges a
    /// Welcome and snapshots without Steam:
    /// <c>LaneFight.exe -batchmode -nographics -lanefight-selftest</c>.
    /// </summary>
    internal sealed class LaneFightSelfTest : MonoBehaviour
    {
        internal const string CommandLineFlag = "-lanefight-selftest";

        private void Start()
        {
            int exitCode = 1;

            try
            {
                Run();
                exitCode = 0;
            }
            catch (Exception ex)
            {
                Debug.LogError("LaneFight self-test failed: " + ex);
            }

            Application.Quit(exitCode);
        }

        private static void Run()
        {
            MatchConfig config = new MatchConfig();
            config.Validate();

            LoopbackTransport.CreatePair(out LoopbackTransport hostSide, out LoopbackTransport clientSide);

            using NetworkMatchHost host = new NetworkMatchHost(hostSide, config, 12345u);
            using NetworkMatchClient client = new NetworkMatchClient(clientSide);

            // Both endpoints must exist before the connect event fires.
            hostSide.Connect();

            for (int i = 0; i < 30; i++)
            {
                host.Tick();
                client.Poll();
            }

            if (!client.IsAssigned)
            {
                throw new InvalidOperationException("The host never assigned a player slot.");
            }

            client.SendInput(new Vec2(1f, 0f), InputButtons.BasicAttack);

            for (int i = 0; i < 10; i++)
            {
                host.Tick();
                client.Poll();
            }

            if (client.LatestSnapshot == null)
            {
                throw new InvalidOperationException("The client never received a snapshot.");
            }

            Debug.Log(
                "LaneFight self-test OK: player " + client.PlayerId
                + ", tick " + client.LatestSnapshot.Tick
                + ", snapshots " + client.SnapshotsReceived
                + ", heroes " + client.LatestSnapshot.Heroes.Length + ".");
        }
    }
}
