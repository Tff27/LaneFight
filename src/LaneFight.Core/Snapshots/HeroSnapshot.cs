using LaneFight.Core.Math;

namespace LaneFight.Core.Snapshots
{
    public readonly struct HeroSnapshot
    {
        public HeroSnapshot(
            int id,
            int team,
            Vec2 position,
            Vec2 velocity,
            float health,
            float attackCooldownRemaining,
            int kills,
            int deaths)
        {
            Id = id;
            Team = team;
            Position = position;
            Velocity = velocity;
            Health = health;
            AttackCooldownRemaining = attackCooldownRemaining;
            Kills = kills;
            Deaths = deaths;
        }

        public int Id { get; }

        public int Team { get; }

        public Vec2 Position { get; }

        public Vec2 Velocity { get; }

        public float Health { get; }

        public float AttackCooldownRemaining { get; }

        public int Kills { get; }

        public int Deaths { get; }
    }
}
