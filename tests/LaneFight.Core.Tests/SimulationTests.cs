using System;
using LaneFight.Core.Math;
using LaneFight.Core.Simulation;

namespace LaneFight.Core.Tests;

public class SimulationTests
{
    [Fact]
    public void Step_AdvancesTickByOne()
    {
        Match match = new Match(TestWorld.CreateConfig(), 1u);

        match.Step(Array.Empty<PlayerInput>());

        Assert.Equal(1, match.Tick);
    }

    [Fact]
    public void Hero_IsClampedToArenaBounds()
    {
        MatchConfig config = TestWorld.CreateConfig(heroesPerTeam: 1);
        Match match = new Match(config, 1u);
        Hero hero = match.Heroes[0];
        PlayerInput[] inputs = { new PlayerInput(0, new Vec2(1f, 0f)) };

        for (int i = 0; i < 500; i++)
        {
            match.Step(inputs);
        }

        Assert.Equal(config.ArenaHalfWidth, hero.Position.X);
    }

    [Fact]
    public void DiagonalInput_IsNormalizedToMoveSpeed()
    {
        MatchConfig config = TestWorld.CreateConfig(heroesPerTeam: 1);
        Match match = new Match(config, 1u);
        Hero hero = match.Heroes[0];
        Vec2 start = hero.Position;

        match.Step(new[] { new PlayerInput(0, new Vec2(1f, 1f)) });

        Vec2 delta = hero.Position - start;
        float expected = config.HeroMoveSpeed * Match.FixedDeltaTime;
        Assert.Equal(expected, delta.Length, 4);
    }

    [Fact]
    public void BasicAttack_DamagesEnemyInRange()
    {
        MatchConfig config = TestWorld.CloseRangeConfig();
        Match match = new Match(config, 1u);
        Hero attacker = match.Heroes[0];
        Hero target = match.Heroes[1];

        match.Step(new[] { new PlayerInput(0, Vec2.Zero, InputButtons.BasicAttack) });

        Assert.Equal(config.HeroMaxHealth - config.BasicAttackDamage, target.Health);
        Assert.True(target.IsAlive);
        Assert.Equal(config.BasicAttackCooldown, attacker.AttackCooldownRemaining);
    }

    [Fact]
    public void BasicAttack_RespectsCooldown()
    {
        MatchConfig config = TestWorld.CloseRangeConfig();
        Match match = new Match(config, 1u);
        Hero target = match.Heroes[1];
        PlayerInput[] inputs = { new PlayerInput(0, Vec2.Zero, InputButtons.BasicAttack) };

        match.Step(inputs);
        Assert.Equal(90f, target.Health);

        match.Step(inputs);
        Assert.Equal(90f, target.Health);

        for (int i = 0; i < 28; i++)
        {
            match.Step(inputs);
        }

        Assert.Equal(80f, target.Health);
    }

    [Fact]
    public void DeadHero_DoesNotMoveOrAttack()
    {
        MatchConfig config = TestWorld.CloseRangeConfig();
        config.BasicAttackDamage = 1000f;
        Match match = new Match(config, 1u);
        Hero attacker = match.Heroes[0];
        Hero target = match.Heroes[1];

        match.Step(new[] { new PlayerInput(0, Vec2.Zero, InputButtons.BasicAttack) });

        Assert.False(target.IsAlive);
        Assert.Equal(1, attacker.Kills);
        Assert.Equal(1, target.Deaths);

        Vec2 deathPosition = target.Position;
        for (int i = 0; i < 10; i++)
        {
            match.Step(new[] { new PlayerInput(1, new Vec2(-1f, 0f), InputButtons.BasicAttack) });
        }

        Assert.Equal(deathPosition.X, target.Position.X);
        Assert.Equal(deathPosition.Y, target.Position.Y);
        Assert.Equal(0f, target.Health);
    }

    [Fact]
    public void UnknownPlayerId_IsIgnored()
    {
        Match match = new Match(TestWorld.CreateConfig(), 1u);
        Vec2 before = match.Heroes[0].Position;

        match.Step(new[] { new PlayerInput(99, new Vec2(1f, 0f)) });

        Assert.Equal(1, match.Tick);
        Assert.Equal(before.X, match.Heroes[0].Position.X);
        Assert.Equal(before.Y, match.Heroes[0].Position.Y);
    }
}
