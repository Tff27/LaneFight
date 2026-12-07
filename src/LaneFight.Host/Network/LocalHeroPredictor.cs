using System;
using System.Collections.Generic;
using LaneFight.Core.Math;
using LaneFight.Core.Simulation;
using LaneFight.Core.Snapshots;

namespace LaneFight.Host.Network
{
    /// <summary>
    /// Client-side predictor for the local hero. Input has to survive the trip to
    /// the host before it shows up in a snapshot, so a client that rendered only
    /// snapshots would feel one round trip behind. Instead the predictor keeps the
    /// inputs it sent but the host has not acknowledged yet, replays them from the
    /// newest authoritative position, and renders that result.
    /// <para>
    /// Movement is per-hero independent in <see cref="Match.Step"/>, and both sides
    /// integrate with <see cref="HeroMotion"/>, so a prediction is exact whenever
    /// every input arrives and the snapshot is current. A dropped input ticks as
    /// idle, exactly like the host would treat it, and the next snapshot corrects
    /// any residual error.
    /// </para>
    /// </summary>
    public sealed class LocalHeroPredictor
    {
        /// <summary>About 400 ms of prediction: enough to hide jitter, not a stall.</summary>
        public const int MaxPredictedTicks = 12;

        /// <summary>Bounded history so a stalled host cannot grow the queue forever.</summary>
        public const int MaxPendingInputs = 32;

        private readonly MatchConfig _config;
        private readonly List<PendingInput> _pending = new List<PendingInput>();

        private bool _hasAuthority;
        private int _authorityTick;
        private Vec2 _authorityPosition;
        private bool _authorityAlive = true;

        public LocalHeroPredictor(MatchConfig config, int playerId)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));

            if (playerId < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(playerId), playerId, "A prediction target must be an assigned hero slot.");
            }

            PlayerId = playerId;
        }

        /// <summary>Hero slot this predictor drives.</summary>
        public int PlayerId { get; }

        /// <summary>Inputs sent but not yet acknowledged by a snapshot.</summary>
        public int PendingInputCount => _pending.Count;

        public void Reset()
        {
            _pending.Clear();
            _hasAuthority = false;
            _authorityTick = 0;
            _authorityPosition = Vec2.Zero;
            _authorityAlive = true;
        }

        /// <summary>
        /// Remembers the intent sent for <paramref name="tick"/> so it can be
        /// replayed until the host acknowledges it. Repeated sends for one tick
        /// (a frame can cover several fixed steps) overwrite instead of duplicating.
        /// </summary>
        public void RecordInput(int tick, Vec2 move)
        {
            if (tick < 0)
            {
                return;
            }

            for (int i = 0; i < _pending.Count; i++)
            {
                if (_pending[i].Tick == tick)
                {
                    _pending[i] = new PendingInput(tick, move);
                    return;
                }

                if (_pending[i].Tick > tick)
                {
                    _pending.Insert(i, new PendingInput(tick, move));
                    Trim();
                    return;
                }
            }

            _pending.Add(new PendingInput(tick, move));
            Trim();
        }

        /// <summary>
        /// Adopts an authoritative snapshot: the local hero's position becomes the
        /// new base and inputs the host has already applied are dropped. Snapshots
        /// older than the current base are ignored.
        /// </summary>
        public void Reconcile(MatchSnapshot snapshot)
        {
            if (snapshot == null)
            {
                throw new ArgumentNullException(nameof(snapshot));
            }

            int index = -1;
            for (int i = 0; i < snapshot.Heroes.Length; i++)
            {
                if (snapshot.Heroes[i].Id == PlayerId)
                {
                    index = i;
                    break;
                }
            }

            if (index < 0)
            {
                return;
            }

            if (_hasAuthority && snapshot.Tick < _authorityTick)
            {
                return;
            }

            HeroSnapshot hero = snapshot.Heroes[index];
            _authorityTick = snapshot.Tick;
            _authorityPosition = hero.Position;
            _authorityAlive = hero.Health > 0f;
            _hasAuthority = true;

            _pending.RemoveAll(input => input.Tick <= snapshot.Tick);
        }

        /// <summary>
        /// Replays pending input from the newest snapshot to the furthest tick we
        /// have input for, capped at <see cref="MaxPredictedTicks"/>. Returns false
        /// until the first snapshot identifies the hero.
        /// </summary>
        public bool TryGetPrediction(out LocalHeroPrediction prediction)
        {
            prediction = default;

            if (!_hasAuthority)
            {
                return false;
            }

            int targetTick = _pending.Count > 0 ? _pending[_pending.Count - 1].Tick : _authorityTick;
            int limit = _authorityTick + MaxPredictedTicks;
            if (targetTick > limit)
            {
                targetTick = limit;
            }

            if (targetTick < _authorityTick)
            {
                targetTick = _authorityTick;
            }

            Vec2 position = _authorityPosition;
            int cursor = 0;

            for (int tick = _authorityTick + 1; tick <= targetTick && _authorityAlive; tick++)
            {
                while (cursor < _pending.Count && _pending[cursor].Tick < tick)
                {
                    cursor++;
                }

                Vec2 move = cursor < _pending.Count && _pending[cursor].Tick == tick
                    ? _pending[cursor].Move
                    : Vec2.Zero;

                position = HeroMotion.Advance(position, HeroMotion.Velocity(move, _config), _config);
            }

            prediction = new LocalHeroPrediction(targetTick, position, _authorityAlive);
            return true;
        }

        private void Trim()
        {
            if (_pending.Count > MaxPendingInputs)
            {
                _pending.RemoveRange(0, _pending.Count - MaxPendingInputs);
            }
        }

        private readonly struct PendingInput
        {
            public PendingInput(int tick, Vec2 move)
            {
                Tick = tick;
                Move = move;
            }

            public int Tick { get; }

            public Vec2 Move { get; }
        }
    }

    /// <summary>Where the local hero should be drawn this frame.</summary>
    public readonly struct LocalHeroPrediction
    {
        public LocalHeroPrediction(int tick, Vec2 position, bool isAlive)
        {
            Tick = tick;
            Position = position;
            IsAlive = isAlive;
        }

        public int Tick { get; }

        public Vec2 Position { get; }

        public bool IsAlive { get; }
    }
}
