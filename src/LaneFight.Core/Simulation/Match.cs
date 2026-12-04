using System;
using System.Collections.Generic;
using LaneFight.Core.Math;
using LaneFight.Core.Snapshots;

namespace LaneFight.Core.Simulation
{
    /// <summary>
    /// The authoritative match simulation. Pure .NET: no engine types, no I/O,
    /// no wall-clock time. Given the same config, seed, and input sequence, it
    /// produces the same state on every run.
    /// </summary>
    public sealed class Match
    {
        public const int TickRate = 30;
        public const float FixedDeltaTime = 1f / TickRate;

        private readonly MatchConfig _config;
        private readonly Hero[] _heroes;
        private readonly PlayerInput[] _inputs;
        private readonly bool[] _hasInput;
        private Rng _rng;

        public Match(MatchConfig config, uint seed)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _config.Validate();

            _rng = new Rng(seed);
            _heroes = new Hero[config.ExpectedHeroCount];
            _inputs = new PlayerInput[_heroes.Length];
            _hasInput = new bool[_heroes.Length];

            SpawnHeroes();
        }

        public MatchConfig Config => _config;

        public int Tick { get; private set; }

        public IReadOnlyList<Hero> Heroes => _heroes;

        public Rng Rng => _rng;

        public void Step(PlayerInput[] inputs)
        {
            if (inputs == null)
            {
                throw new ArgumentNullException(nameof(inputs));
            }

            Array.Clear(_hasInput, 0, _hasInput.Length);
            for (int i = 0; i < inputs.Length; i++)
            {
                PlayerInput input = inputs[i];
                if (input.PlayerId < 0 || input.PlayerId >= _heroes.Length)
                {
                    continue;
                }

                _inputs[input.PlayerId] = input;
                _hasInput[input.PlayerId] = true;
            }

            Tick++;

            for (int i = 0; i < _heroes.Length; i++)
            {
                Hero hero = _heroes[i];
                if (!hero.IsAlive)
                {
                    hero.Velocity = Vec2.Zero;
                    continue;
                }

                if (hero.AttackCooldownRemaining > 0f)
                {
                    hero.AttackCooldownRemaining = MathF.Max(0f, hero.AttackCooldownRemaining - FixedDeltaTime);
                }

                Vec2 rawMove = _hasInput[i] ? _inputs[i].Move : Vec2.Zero;
                if (!IsFinite(rawMove.X) || !IsFinite(rawMove.Y))
                {
                    rawMove = Vec2.Zero;
                }

                hero.Velocity = rawMove.ClampedToLength(1f) * _config.HeroMoveSpeed;
                hero.Position = ClampToArena(hero.Position + (hero.Velocity * FixedDeltaTime));
            }

            for (int i = 0; i < _heroes.Length; i++)
            {
                Hero attacker = _heroes[i];
                if (!attacker.IsAlive || !_hasInput[i])
                {
                    continue;
                }

                if ((_inputs[i].Buttons & InputButtons.BasicAttack) == 0)
                {
                    continue;
                }

                if (attacker.AttackCooldownRemaining > 0f)
                {
                    continue;
                }

                TryBasicAttack(attacker);
            }
        }

        public MatchSnapshot CreateSnapshot()
        {
            HeroSnapshot[] heroes = new HeroSnapshot[_heroes.Length];
            for (int i = 0; i < _heroes.Length; i++)
            {
                Hero hero = _heroes[i];
                heroes[i] = new HeroSnapshot(
                    hero.Id,
                    hero.Team,
                    hero.Position,
                    hero.Velocity,
                    hero.Health,
                    hero.AttackCooldownRemaining,
                    hero.Kills,
                    hero.Deaths);
            }

            return new MatchSnapshot(Tick, _rng.State, heroes);
        }

        public ulong ComputeStateHash()
        {
            MatchSnapshot snapshot = CreateSnapshot();
            byte[] buffer = new byte[SnapshotWriter.MaxSizeFor(snapshot.Heroes.Length)];
            int length = SnapshotWriter.Write(snapshot, buffer);
            return SnapshotHash.Compute(buffer, length);
        }

        private void SpawnHeroes()
        {
            float spawnX = _config.ArenaHalfWidth * 0.5f;
            int id = 0;

            for (int team = 0; team < _config.Teams; team++)
            {
                float x = team == 0 ? -spawnX : spawnX;
                for (int index = 0; index < _config.HeroesPerTeam; index++)
                {
                    float y = (index - ((_config.HeroesPerTeam - 1) * 0.5f)) * _config.SpawnSpacing;
                    _heroes[id] = new Hero(id, team, new Vec2(x, y), _config.HeroMaxHealth);
                    id++;
                }
            }
        }

        private void TryBasicAttack(Hero attacker)
        {
            attacker.AttackCooldownRemaining = _config.BasicAttackCooldown;

            float rangeSquared = _config.BasicAttackRange * _config.BasicAttackRange;
            float bestDistanceSquared = float.MaxValue;
            Hero? target = null;

            for (int i = 0; i < _heroes.Length; i++)
            {
                Hero candidate = _heroes[i];
                if (!candidate.IsAlive || candidate.Team == attacker.Team)
                {
                    continue;
                }

                float distanceSquared = (candidate.Position - attacker.Position).LengthSquared;
                if (distanceSquared > rangeSquared || distanceSquared >= bestDistanceSquared)
                {
                    continue;
                }

                bestDistanceSquared = distanceSquared;
                target = candidate;
            }

            if (target == null)
            {
                return;
            }

            target.Health = MathF.Max(0f, target.Health - _config.BasicAttackDamage);
            if (!target.IsAlive)
            {
                target.Deaths++;
                attacker.Kills++;
            }
        }

        private Vec2 ClampToArena(Vec2 position)
        {
            float x = MathF.Max(-_config.ArenaHalfWidth, MathF.Min(_config.ArenaHalfWidth, position.X));
            float y = MathF.Max(-_config.ArenaHalfHeight, MathF.Min(_config.ArenaHalfHeight, position.Y));
            return new Vec2(x, y);
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
