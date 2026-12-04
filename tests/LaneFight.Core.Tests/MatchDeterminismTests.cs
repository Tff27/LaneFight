using System;
using LaneFight.Core.Math;
using LaneFight.Core.Simulation;
using LaneFight.Core.Snapshots;

namespace LaneFight.Core.Tests;

public class MatchDeterminismTests
{
    [Fact]
    public void SameSeedAndInputs_ProduceIdenticalHashesEveryTick()
    {
        Match first = new Match(TestWorld.CreateConfig(), 0xDEADBEEFu);
        Match second = new Match(TestWorld.CreateConfig(), 0xDEADBEEFu);

        for (int tick = 0; tick < 600; tick++)
        {
            PlayerInput[] inputs = TestWorld.ScriptedInputs(tick, first.Heroes.Count);
            first.Step(inputs);
            second.Step(inputs);

            Assert.Equal(first.ComputeStateHash(), second.ComputeStateHash());
        }

        AssertSnapshotsEqual(first.CreateSnapshot(), second.CreateSnapshot());
    }

    [Fact]
    public void RecordedInputs_ReplayToIdenticalFinalState()
    {
        Match original = new Match(TestWorld.CreateConfig(), 777u);
        PlayerInput[][] recording = new PlayerInput[300][];

        for (int tick = 0; tick < recording.Length; tick++)
        {
            recording[tick] = TestWorld.ScriptedInputs(tick, original.Heroes.Count);
            original.Step(recording[tick]);
        }

        Match replay = new Match(TestWorld.CreateConfig(), 777u);
        for (int tick = 0; tick < recording.Length; tick++)
        {
            replay.Step(recording[tick]);
        }

        Assert.Equal(original.ComputeStateHash(), replay.ComputeStateHash());
        AssertSnapshotsEqual(original.CreateSnapshot(), replay.CreateSnapshot());
    }

    [Fact]
    public void DifferentSeeds_ProduceDifferentHashes()
    {
        Match first = new Match(TestWorld.CreateConfig(), 1u);
        Match second = new Match(TestWorld.CreateConfig(), 2u);
        PlayerInput[] inputs = TestWorld.ScriptedInputs(0, first.Heroes.Count);

        first.Step(inputs);
        second.Step(inputs);

        Assert.NotEqual(first.ComputeStateHash(), second.ComputeStateHash());
    }

    [Fact]
    public void DivergentInputs_ProduceDifferentHashes()
    {
        Match first = new Match(TestWorld.CreateConfig(), 99u);
        Match second = new Match(TestWorld.CreateConfig(), 99u);

        for (int tick = 0; tick < 150; tick++)
        {
            PlayerInput[] inputs = TestWorld.ScriptedInputs(tick, first.Heroes.Count);
            first.Step(inputs);
            second.Step(inputs);
        }

        PlayerInput[] divergent = new PlayerInput[first.Heroes.Count];
        for (int i = 0; i < divergent.Length; i++)
        {
            divergent[i] = new PlayerInput(i, new Vec2(1f, 0f));
        }

        first.Step(divergent);
        second.Step(Array.Empty<PlayerInput>());

        Assert.NotEqual(first.ComputeStateHash(), second.ComputeStateHash());
    }

    private static void AssertSnapshotsEqual(MatchSnapshot expected, MatchSnapshot actual)
    {
        Assert.Equal(expected.Tick, actual.Tick);
        Assert.Equal(expected.RngState, actual.RngState);
        Assert.Equal(expected.Heroes.Length, actual.Heroes.Length);

        for (int i = 0; i < expected.Heroes.Length; i++)
        {
            HeroSnapshot expectedHero = expected.Heroes[i];
            HeroSnapshot actualHero = actual.Heroes[i];

            Assert.Equal(expectedHero.Id, actualHero.Id);
            Assert.Equal(expectedHero.Team, actualHero.Team);
            Assert.Equal(expectedHero.Position.X, actualHero.Position.X);
            Assert.Equal(expectedHero.Position.Y, actualHero.Position.Y);
            Assert.Equal(expectedHero.Velocity.X, actualHero.Velocity.X);
            Assert.Equal(expectedHero.Velocity.Y, actualHero.Velocity.Y);
            Assert.Equal(expectedHero.Health, actualHero.Health);
            Assert.Equal(expectedHero.AttackCooldownRemaining, actualHero.AttackCooldownRemaining);
            Assert.Equal(expectedHero.Kills, actualHero.Kills);
            Assert.Equal(expectedHero.Deaths, actualHero.Deaths);
        }
    }
}
