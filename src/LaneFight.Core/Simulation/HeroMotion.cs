using System;
using LaneFight.Core.Math;

namespace LaneFight.Core.Simulation
{
    /// <summary>
    /// Hero movement integration shared by the authoritative simulation and the
    /// client-side predictor. Keeping one implementation makes a predicted hero
    /// bit-identical to the host for the same input sequence.
    /// </summary>
    public static class HeroMotion
    {
        /// <summary>
        /// Sanitises an intent (NaN/Inf becomes zero) and limits it to unit length,
        /// so diagonals cannot move faster than a straight line.
        /// </summary>
        public static Vec2 Normalize(Vec2 rawMove)
        {
            if (!NeedsSanitising(rawMove))
            {
                return rawMove.ClampedToLength(1f);
            }

            return Vec2.Zero;
        }

        /// <summary>Velocity produced by an intent, in world units per second.</summary>
        public static Vec2 Velocity(Vec2 rawMove, MatchConfig config)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            return Normalize(rawMove) * config.HeroMoveSpeed;
        }

        /// <summary>
        /// Advances a position by one fixed tick of <paramref name="velocity"/> and
        /// clamps the result to the arena bounds.
        /// </summary>
        public static Vec2 Advance(Vec2 position, Vec2 velocity, MatchConfig config)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            return ClampToArena(position + (velocity * Match.FixedDeltaTime), config);
        }

        public static Vec2 ClampToArena(Vec2 position, MatchConfig config)
        {
            float x = MathF.Max(-config.ArenaHalfWidth, MathF.Min(config.ArenaHalfWidth, position.X));
            float y = MathF.Max(-config.ArenaHalfHeight, MathF.Min(config.ArenaHalfHeight, position.Y));
            return new Vec2(x, y);
        }

        private static bool NeedsSanitising(Vec2 value) =>
            float.IsNaN(value.X) || float.IsNaN(value.Y)
            || float.IsInfinity(value.X) || float.IsInfinity(value.Y);
    }
}
