using System;

namespace LaneFight.Core.Simulation
{
    /// <summary>
    /// Tuning data for a match. Treated as read-only once a <see cref="Match"/> is created.
    /// </summary>
    public sealed class MatchConfig
    {
        public int Teams { get; set; } = 2;

        public int HeroesPerTeam { get; set; } = 2;

        public float ArenaHalfWidth { get; set; } = 20f;

        public float ArenaHalfHeight { get; set; } = 12f;

        public float HeroMoveSpeed { get; set; } = 6f;

        public float HeroMaxHealth { get; set; } = 100f;

        public float BasicAttackRange { get; set; } = 4f;

        public float BasicAttackDamage { get; set; } = 10f;

        public float BasicAttackCooldown { get; set; } = 0.5f;

        public float SpawnSpacing { get; set; } = 2f;

        public int ExpectedHeroCount => Teams * HeroesPerTeam;

        public void Validate()
        {
            if (Teams != 2)
            {
                throw new ArgumentOutOfRangeException(nameof(Teams), Teams, "M0 supports exactly two teams.");
            }

            if (HeroesPerTeam < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(HeroesPerTeam), HeroesPerTeam, "At least one hero per team is required.");
            }

            RequirePositive(ArenaHalfWidth, nameof(ArenaHalfWidth));
            RequirePositive(ArenaHalfHeight, nameof(ArenaHalfHeight));
            RequirePositive(HeroMoveSpeed, nameof(HeroMoveSpeed));
            RequirePositive(HeroMaxHealth, nameof(HeroMaxHealth));
            RequireNonNegative(BasicAttackRange, nameof(BasicAttackRange));
            RequireNonNegative(BasicAttackDamage, nameof(BasicAttackDamage));
            RequireNonNegative(BasicAttackCooldown, nameof(BasicAttackCooldown));
            RequireNonNegative(SpawnSpacing, nameof(SpawnSpacing));
        }

        private static void RequirePositive(float value, string name)
        {
            if (!IsFinite(value) || value <= 0f)
            {
                throw new ArgumentOutOfRangeException(name, value, "Value must be finite and greater than zero.");
            }
        }

        private static void RequireNonNegative(float value, string name)
        {
            if (!IsFinite(value) || value < 0f)
            {
                throw new ArgumentOutOfRangeException(name, value, "Value must be finite and non-negative.");
            }
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
