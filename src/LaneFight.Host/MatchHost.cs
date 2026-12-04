using System;
using LaneFight.Core.Simulation;

namespace LaneFight.Host
{
    /// <summary>
    /// Thin authoritative facade around <see cref="Match"/>. The same type runs
    /// in-process for a listen server and inside LaneFight.Server for a dedicated
    /// server; transport details live outside it.
    /// </summary>
    public sealed class MatchHost
    {
        private static readonly PlayerInput[] NoInputs = Array.Empty<PlayerInput>();

        public MatchHost(MatchConfig config, uint seed)
        {
            Match = new Match(config, seed);
        }

        public Match Match { get; }

        public void Advance(PlayerInput[] inputs) => Match.Step(inputs);

        public void AdvanceIdle() => Match.Step(NoInputs);
    }
}
