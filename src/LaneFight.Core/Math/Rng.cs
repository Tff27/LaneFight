using System;

namespace LaneFight.Core.Math
{
    /// <summary>
    /// Deterministic xorshift32 generator. Matches must never use System.Random:
    /// the server and any replay tooling need the exact same sequence.
    /// </summary>
    public struct Rng
    {
        private const uint FallbackSeed = 0x9E3779B9u;

        private uint _state;

        public Rng(uint seed)
        {
            _state = NormalizeSeed(seed);
        }

        public uint State => _state;

        public uint NextUInt()
        {
            uint x = _state;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _state = x;
            return x;
        }

        public int NextInt(int maxExclusive)
        {
            if (maxExclusive <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxExclusive));
            }

            return (int)(NextUInt() % (uint)maxExclusive);
        }

        public float NextFloat() => (NextUInt() >> 8) * (1f / 16777216f);

        public void Reseed(uint seed) => _state = NormalizeSeed(seed);

        private static uint NormalizeSeed(uint seed) => seed == 0u ? FallbackSeed : seed;
    }
}
