using System;

namespace LaneFight.Core.Snapshots
{
    public sealed class MatchSnapshot
    {
        public MatchSnapshot(int tick, uint rngState, HeroSnapshot[] heroes)
        {
            Tick = tick;
            RngState = rngState;
            Heroes = heroes ?? throw new ArgumentNullException(nameof(heroes));
        }

        public int Tick { get; }

        public uint RngState { get; }

        public HeroSnapshot[] Heroes { get; }
    }
}
