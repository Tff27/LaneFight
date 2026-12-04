using LaneFight.Core.Math;

namespace LaneFight.Core.Simulation
{
    public sealed class Hero
    {
        internal Hero(int id, int team, Vec2 spawnPosition, float maxHealth)
        {
            Id = id;
            Team = team;
            Position = spawnPosition;
            Velocity = Vec2.Zero;
            MaxHealth = maxHealth;
            Health = maxHealth;
        }

        public int Id { get; }

        public int Team { get; }

        public Vec2 Position { get; internal set; }

        public Vec2 Velocity { get; internal set; }

        public float Health { get; internal set; }

        public float MaxHealth { get; }

        public float AttackCooldownRemaining { get; internal set; }

        public int Kills { get; internal set; }

        public int Deaths { get; internal set; }

        public bool IsAlive => Health > 0f;
    }
}
