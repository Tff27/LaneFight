using System;
using LaneFight.Core.Math;
using LaneFight.Core.Simulation;
using LaneFight.Core.Snapshots;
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

            // The self-test spawns teams 20 units apart. A long attack range makes
            // the basic attack land so the run covers the damage-feedback path too.
            config.BasicAttackRange = 50f;
            config.Validate();

            LoopbackTransport.CreatePair(out LoopbackTransport hostSide, out LoopbackTransport clientSide);

            // Listen server: the host plays hero 0 so the self-test covers both the
            // local-input path and the remote peer path.
            using NetworkMatchHost host = new NetworkMatchHost(hostSide, config, 12345u, 0);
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

            if (client.PlayerId == host.LocalPlayerId)
            {
                throw new InvalidOperationException(
                    "The host's local slot " + host.LocalPlayerId + " was handed to a remote peer.");
            }

            float hostStartX = host.Match.Heroes[host.LocalPlayerId].Position.X;
            client.SendInput(new Vec2(1f, 0f), InputButtons.BasicAttack);

            // Baseline before the attacks land; the tracker only reports drops that
            // happen after it has seen a snapshot.
            DamageTracker damage = new DamageTracker();
            damage.Observe(host.Match.CreateSnapshot());

            for (int i = 0; i < 10; i++)
            {
                host.SubmitLocalInput(new Vec2(1f, 0f), i == 0 ? InputButtons.BasicAttack : InputButtons.None);
                host.Tick();
                client.Poll();
            }

            if (host.Match.Heroes[host.LocalPlayerId].Position.X <= hostStartX)
            {
                throw new InvalidOperationException("The host's local hero ignored its input.");
            }

            if (client.LatestSnapshot == null)
            {
                throw new InvalidOperationException("The client never received a snapshot.");
            }

            // Interpolation and prediction live in the shared libraries, so prove
            // they load and work inside the engine too.
            MatchSnapshot latest = client.LatestSnapshot;

            SnapshotTimeline timeline = new SnapshotTimeline();
            timeline.Add(latest);
            if (!timeline.Sample(latest.Tick))
            {
                throw new InvalidOperationException("The snapshot timeline could not sample a snapshot.");
            }

            LocalHeroPredictor predictor = new LocalHeroPredictor(config, client.PlayerId);
            predictor.Reconcile(latest);

            int nextTick = latest.Tick + 1;
            predictor.RecordInput(nextTick, new Vec2(1f, 0f));
            if (!predictor.TryGetPrediction(out LocalHeroPrediction prediction) || prediction.Tick != nextTick)
            {
                throw new InvalidOperationException("The local hero predictor did not advance.");
            }

            if (prediction.Position.X <= latest.Heroes[client.PlayerId].Position.X)
            {
                throw new InvalidOperationException("The predicted hero ignored its input.");
            }

            damage.Observe(host.Match.CreateSnapshot());
            if (!damage.TryDequeue(out DamageEvent damageEvent) || damageEvent.Amount <= 0f)
            {
                throw new InvalidOperationException("A landed basic attack produced no damage event.");
            }

            Debug.Log(
                "LaneFight self-test OK: host player " + host.LocalPlayerId
                + ", remote player " + client.PlayerId
                + ", tick " + latest.Tick
                + ", predicted tick " + prediction.Tick
                + ", snapshots " + client.SnapshotsReceived
                + ", damage " + damageEvent.Amount.ToString("0")
                + ", heroes " + latest.Heroes.Length + ".");
        }
    }
}
