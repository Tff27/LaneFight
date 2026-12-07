using System;
using System.Collections.Generic;
using LaneFight.Core.Snapshots;

namespace LaneFight.Host.Network
{
    /// <summary>
    /// Turns health drops between consecutive snapshots into damage events. The
    /// wire format stays unchanged: the host does not need to send anything extra
    /// for a client to react to a hit, and the same code serves a listen server
    /// and a remote client.
    /// <para>
    /// The first observation only records a baseline. Stale and duplicate ticks
    /// are ignored, so unreliable delivery cannot produce a second hit event.
    /// </para>
    /// </summary>
    public sealed class DamageTracker
    {
        private readonly Dictionary<int, float> _health = new Dictionary<int, float>();
        private readonly Queue<DamageEvent> _events = new Queue<DamageEvent>();
        private int _lastTick = int.MinValue;

        /// <summary>Folds one snapshot into the tracker and queues any damage.</summary>
        public void Observe(MatchSnapshot snapshot)
        {
            if (snapshot == null)
            {
                throw new ArgumentNullException(nameof(snapshot));
            }

            if (snapshot.Tick <= _lastTick)
            {
                return;
            }

            _lastTick = snapshot.Tick;

            for (int i = 0; i < snapshot.Heroes.Length; i++)
            {
                HeroSnapshot hero = snapshot.Heroes[i];

                if (_health.TryGetValue(hero.Id, out float previous))
                {
                    float amount = previous - hero.Health;
                    if (amount > 0f)
                    {
                        _events.Enqueue(new DamageEvent(
                            hero.Id,
                            amount,
                            hero.Health <= 0f,
                            snapshot.Tick));
                    }
                }

                _health[hero.Id] = hero.Health;
            }
        }

        /// <summary>Removes the oldest queued damage event, if any.</summary>
        public bool TryDequeue(out DamageEvent damage) => _events.TryDequeue(out damage);

        /// <summary>Drops the baseline and queued events, e.g. when leaving a match.</summary>
        public void Reset()
        {
            _health.Clear();
            _events.Clear();
            _lastTick = int.MinValue;
        }
    }

    /// <summary>Damage a hero took between two snapshots.</summary>
    public readonly struct DamageEvent
    {
        public DamageEvent(int heroId, float amount, bool killed, int tick)
        {
            HeroId = heroId;
            Amount = amount;
            Killed = killed;
            Tick = tick;
        }

        public int HeroId { get; }

        public float Amount { get; }

        /// <summary>True when this damage reduced the hero to zero health.</summary>
        public bool Killed { get; }

        public int Tick { get; }
    }
}
