using LaneFight.Core.Math;

namespace LaneFight.UnityClient
{
    /// <summary>
    /// One hero exactly as the arena view should draw it this frame. Remote heroes
    /// come from interpolated snapshots and the local hero from client prediction,
    /// so the view never needs to know which is which.
    /// </summary>
    public readonly struct HeroView
    {
        public HeroView(int id, int team, Vec2 position, float health)
        {
            Id = id;
            Team = team;
            Position = position;
            Health = health;
        }

        public int Id { get; }

        public int Team { get; }

        public Vec2 Position { get; }

        public float Health { get; }

        public bool IsAlive => Health > 0f;
    }
}
