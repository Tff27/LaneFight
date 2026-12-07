using System;
using LaneFight.Core.Math;
using LaneFight.Core.Simulation;
using LaneFight.Core.Snapshots;

namespace LaneFight.Host.Network
{
    /// <summary>
    /// Client-side ring buffer of snapshots plus the render cursor used to draw
    /// remote heroes slightly in the past. Rendering behind the newest snapshot
    /// hides jitter and packet loss: instead of teleporting a hero to each packet,
    /// the view lerps between the two snapshots that bracket the render tick.
    /// <para>
    /// Pure .NET so the Unity client and the tests share one implementation. The
    /// owning host's own hero is deliberately not interpolated; a listen server has
    /// authoritative state and a client predicts its own hero instead.
    /// </para>
    /// </summary>
    public sealed class SnapshotTimeline
    {
        /// <summary>Enough for about a quarter second of history at 30 Hz.</summary>
        public const int DefaultCapacity = 8;

        /// <summary>Two ticks (~66 ms) of buffer absorbs jitter without feeling laggy.</summary>
        public const int DefaultInterpolationDelayTicks = 2;

        private const float DriftToleranceTicks = 0.05f;
        private const float MinPlaybackRate = 0.85f;
        private const float MaxPlaybackRate = 1.15f;

        private readonly MatchSnapshot[] _snapshots;
        private readonly int _interpolationDelayTicks;

        private InterpolatedHero[] _heroes = new InterpolatedHero[0];
        private int _heroCount;
        private int _start;
        private int _count;

        public SnapshotTimeline(
            int capacity = DefaultCapacity,
            int interpolationDelayTicks = DefaultInterpolationDelayTicks)
        {
            if (capacity < 2)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "At least two snapshots are required.");
            }

            if (interpolationDelayTicks < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(interpolationDelayTicks),
                    interpolationDelayTicks,
                    "The interpolation delay cannot be negative.");
            }

            _snapshots = new MatchSnapshot[capacity];
            _interpolationDelayTicks = interpolationDelayTicks;
        }

        /// <summary>Snapshots currently buffered.</summary>
        public int Count => _count;

        /// <summary>Newest buffered tick, or -1 when empty.</summary>
        public int NewestTick => _count == 0 ? -1 : _snapshots[Index(_count - 1)].Tick;

        /// <summary>Oldest buffered tick, or -1 when empty.</summary>
        public int OldestTick => _count == 0 ? -1 : _snapshots[Index(0)].Tick;

        /// <summary>Fractional tick the view is currently drawn at.</summary>
        public float RenderTick { get; private set; }

        /// <summary>Heroes in the last sampled frame, or 0 before the first sample.</summary>
        public int HeroCount => _heroCount;

        /// <summary>
        /// Buffers a snapshot. Duplicates and out-of-order packets are ignored, so
        /// unreliable delivery cannot move the view backwards.
        /// </summary>
        public bool Add(MatchSnapshot snapshot)
        {
            if (snapshot == null)
            {
                throw new ArgumentNullException(nameof(snapshot));
            }

            if (_count > 0 && snapshot.Tick <= NewestTick)
            {
                return false;
            }

            EnsureHeroCapacity(snapshot.Heroes.Length);

            if (_count == _snapshots.Length)
            {
                _snapshots[_start] = snapshot;
                _start = (_start + 1) % _snapshots.Length;
            }
            else
            {
                _snapshots[Index(_count)] = snapshot;
                _count++;
            }

            if (_count == 1)
            {
                // Start at the first frame we can actually draw instead of racing
                // the playback rate from zero.
                RenderTick = Math.Max(0, snapshot.Tick - _interpolationDelayTicks);
            }

            return true;
        }

        public void Clear()
        {
            Array.Clear(_snapshots, 0, _snapshots.Length);
            _count = 0;
            _start = 0;
            _heroCount = 0;
            RenderTick = 0f;
        }

        /// <summary>
        /// Advances the render cursor by wall-clock time, correcting drift toward
        /// <c>NewestTick - InterpolationDelayTicks</c> with a +/-15% playback rate.
        /// Never runs past the newest snapshot: extrapolation invents positions.
        /// </summary>
        public void Advance(float deltaSeconds)
        {
            if (_count == 0 || deltaSeconds <= 0f || float.IsNaN(deltaSeconds) || float.IsInfinity(deltaSeconds))
            {
                return;
            }

            float newest = NewestTick;
            float target = newest - _interpolationDelayTicks;
            float drift = RenderTick - target;

            float rate = 1f;
            if (drift > DriftToleranceTicks)
            {
                rate = MinPlaybackRate;
            }
            else if (drift < -DriftToleranceTicks)
            {
                rate = MaxPlaybackRate;
            }

            RenderTick += deltaSeconds * Match.TickRate * rate;

            float oldest = OldestTick;
            if (RenderTick < oldest)
            {
                RenderTick = oldest;
            }

            if (RenderTick > newest)
            {
                RenderTick = newest;
            }
        }

        /// <summary>Fills this frame from the current render cursor.</summary>
        public bool Sample() => Sample(RenderTick);

        /// <summary>
        /// Fills this frame at an arbitrary tick. Positions and velocities are lerped
        /// between the bracketing snapshots; kills and deaths come from the newer one
        /// so the scoreboard is never a tick stale.
        /// </summary>
        public bool Sample(float renderTick)
        {
            if (_count == 0)
            {
                _heroCount = 0;
                return false;
            }

            MatchSnapshot oldest = _snapshots[Index(0)];
            MatchSnapshot newest = _snapshots[Index(_count - 1)];

            if (renderTick <= oldest.Tick)
            {
                Copy(oldest, oldest, 0f);
                return true;
            }

            if (renderTick >= newest.Tick)
            {
                Copy(newest, newest, 1f);
                return true;
            }

            for (int i = 1; i < _count; i++)
            {
                MatchSnapshot next = _snapshots[Index(i)];
                if (next.Tick < renderTick)
                {
                    continue;
                }

                MatchSnapshot previous = _snapshots[Index(i - 1)];
                float span = next.Tick - previous.Tick;
                float t = span <= 0f ? 1f : (renderTick - previous.Tick) / span;
                Copy(previous, next, t);
                return true;
            }

            Copy(newest, newest, 1f);
            return true;
        }

        /// <summary>Interpolated hero from the last <see cref="Sample()"/>.</summary>
        public InterpolatedHero GetHero(int index)
        {
            if (index < 0 || index >= _heroCount)
            {
                throw new ArgumentOutOfRangeException(nameof(index), index, "No such hero in the sampled frame.");
            }

            return _heroes[index];
        }

        private void Copy(MatchSnapshot older, MatchSnapshot newer, float t)
        {
            if (older.Heroes.Length == 0)
            {
                _heroCount = 0;
                return;
            }

            EnsureHeroCapacity(older.Heroes.Length);

            int count = Math.Min(older.Heroes.Length, newer.Heroes.Length);
            for (int i = 0; i < count; i++)
            {
                HeroSnapshot a = older.Heroes[i];
                HeroSnapshot b = newer.Heroes[i];

                if (a.Id != b.Id || a.Team != b.Team)
                {
                    // Layout changed between packets (should not happen today). Trust
                    // the newer snapshot rather than interpolating mismatched heroes.
                    _heroes[i] = new InterpolatedHero(b);
                    continue;
                }

                _heroes[i] = new InterpolatedHero(a, b, t);
            }

            _heroCount = count;
        }

        private void EnsureHeroCapacity(int count)
        {
            if (_heroes.Length < count)
            {
                _heroes = new InterpolatedHero[Math.Max(count, _heroes.Length * 2)];
            }
        }

        private int Index(int offset) => (_start + offset) % _snapshots.Length;

        private static float Lerp(float from, float to, float t) => from + ((to - from) * t);

        private static Vec2 Lerp(Vec2 from, Vec2 to, float t) =>
            new Vec2(Lerp(from.X, to.X, t), Lerp(from.Y, to.Y, t));
    }

    /// <summary>One hero as drawn this frame.</summary>
    public readonly struct InterpolatedHero
    {
        public InterpolatedHero(HeroSnapshot snapshot)
        {
            Id = snapshot.Id;
            Team = snapshot.Team;
            Position = snapshot.Position;
            Velocity = snapshot.Velocity;
            Health = snapshot.Health;
            Kills = snapshot.Kills;
            Deaths = snapshot.Deaths;
        }

        public InterpolatedHero(HeroSnapshot older, HeroSnapshot newer, float t)
        {
            Id = newer.Id;
            Team = newer.Team;
            Position = Lerp(older.Position, newer.Position, t);
            Velocity = Lerp(older.Velocity, newer.Velocity, t);

            // Death and respawn are discrete events: never draw a hero as alive on
            // the way down to zero or as dead on the way up. Position still lerps.
            Health = older.Health <= 0f || newer.Health <= 0f
                ? newer.Health
                : Lerp(older.Health, newer.Health, t);

            Kills = newer.Kills;
            Deaths = newer.Deaths;
        }

        public int Id { get; }

        public int Team { get; }

        public Vec2 Position { get; }

        public Vec2 Velocity { get; }

        public float Health { get; }

        public int Kills { get; }

        public int Deaths { get; }

        public bool IsAlive => Health > 0f;

        private static float Lerp(float from, float to, float t) => from + ((to - from) * t);

        private static Vec2 Lerp(Vec2 from, Vec2 to, float t) =>
            new Vec2(Lerp(from.X, to.X, t), Lerp(from.Y, to.Y, t));
    }
}
