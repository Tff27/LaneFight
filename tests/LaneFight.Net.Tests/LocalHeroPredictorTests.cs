using System;
using LaneFight.Core.Math;
using LaneFight.Core.Simulation;
using LaneFight.Core.Snapshots;
using LaneFight.Host.Network;

namespace LaneFight.Net.Tests;

public class LocalHeroPredictorTests
{
    private static readonly Vec2 Diagonal = new Vec2(0.5f, 0.25f);

    [Fact]
    public void PredictionIsUnavailableBeforeTheFirstSnapshot()
    {
        LocalHeroPredictor predictor = new LocalHeroPredictor(new MatchConfig(), playerId: 0);

        Assert.False(predictor.TryGetPrediction(out _));
        Assert.False(predictor.TryGetPrediction(out LocalHeroPrediction prediction));
        Assert.Equal(0, prediction.Tick);
    }

    [Fact]
    public void SnapshotWithoutPendingInputPredictsItsOwnPosition()
    {
        LocalHeroPredictor predictor = new LocalHeroPredictor(new MatchConfig(), playerId: 0);
        predictor.Reconcile(Snapshot(10, new Vec2(3f, -2f)));

        Assert.True(predictor.TryGetPrediction(out LocalHeroPrediction prediction));
        Assert.Equal(10, prediction.Tick);
        Assert.Equal(3f, prediction.Position.X);
        Assert.Equal(-2f, prediction.Position.Y);
        Assert.True(prediction.IsAlive);
    }

    [Fact]
    public void PredictionMatchesTheSimulationForTheSameInput()
    {
        MatchConfig config = new MatchConfig();
        LocalHeroPredictor predictor = new LocalHeroPredictor(config, playerId: 0);
        Match match = new Match(config, 7u);
        predictor.Reconcile(match.CreateSnapshot());

        for (int tick = 1; tick <= LocalHeroPredictor.MaxPredictedTicks - 2; tick++)
        {
            predictor.RecordInput(tick, Diagonal);
            match.Step(new[] { new PlayerInput(0, Diagonal) });

            Assert.True(predictor.TryGetPrediction(out LocalHeroPrediction prediction));
            Assert.Equal(tick, prediction.Tick);
            Assert.Equal(match.Heroes[0].Position.X, prediction.Position.X, 5);
            Assert.Equal(match.Heroes[0].Position.Y, prediction.Position.Y, 5);
        }
    }

    [Fact]
    public void MissingTicksArePredictedAsIdleLikeTheHost()
    {
        MatchConfig config = new MatchConfig();
        LocalHeroPredictor predictor = new LocalHeroPredictor(config, playerId: 0);
        Match match = new Match(config, 11u);
        predictor.Reconcile(match.CreateSnapshot());

        for (int tick = 1; tick <= 4; tick++)
        {
            if (tick == 2)
            {
                // Simulate a dropped input packet: the host treats the tick as idle.
                match.Step(Array.Empty<PlayerInput>());
                continue;
            }

            predictor.RecordInput(tick, Diagonal);
            match.Step(new[] { new PlayerInput(0, Diagonal) });
        }

        Assert.True(predictor.TryGetPrediction(out LocalHeroPrediction prediction));
        Assert.Equal(4, prediction.Tick);
        Assert.Equal(match.Heroes[0].Position.X, prediction.Position.X, 5);
        Assert.Equal(match.Heroes[0].Position.Y, prediction.Position.Y, 5);
    }

    [Fact]
    public void AcknowledgedInputsAreDroppedInsteadOfReplayedAgain()
    {
        MatchConfig config = new MatchConfig();
        LocalHeroPredictor predictor = new LocalHeroPredictor(config, playerId: 0);
        predictor.RecordInput(1, Diagonal);
        predictor.RecordInput(2, Diagonal);

        // The host has already applied ticks 1 and 2; their position includes both.
        Vec2 applied = new Vec2(1.25f, 0.5f);
        predictor.Reconcile(Snapshot(2, applied));

        Assert.Equal(0, predictor.PendingInputCount);
        Assert.True(predictor.TryGetPrediction(out LocalHeroPrediction prediction));
        Assert.Equal(2, prediction.Tick);
        Assert.Equal(applied.X, prediction.Position.X);
        Assert.Equal(applied.Y, prediction.Position.Y);
    }

    [Fact]
    public void OnlyInputsAfterTheSnapshotAreReplayed()
    {
        MatchConfig config = new MatchConfig();
        LocalHeroPredictor predictor = new LocalHeroPredictor(config, playerId: 0);
        predictor.RecordInput(1, Diagonal);
        predictor.RecordInput(2, Diagonal);
        predictor.RecordInput(3, Diagonal);
        predictor.Reconcile(Snapshot(2, new Vec2(1.25f, 0.5f)));

        Assert.Equal(1, predictor.PendingInputCount);
        Assert.True(predictor.TryGetPrediction(out LocalHeroPrediction prediction));
        Assert.Equal(3, prediction.Tick);
    }

    [Fact]
    public void ResendingOneTickReplacesItsMove()
    {
        MatchConfig config = new MatchConfig();
        LocalHeroPredictor predictor = new LocalHeroPredictor(config, playerId: 0);
        Match match = new Match(config, 3u);
        predictor.Reconcile(match.CreateSnapshot());

        predictor.RecordInput(1, new Vec2(1f, 0f));
        predictor.RecordInput(1, new Vec2(0f, 1f));

        match.Step(new[] { new PlayerInput(0, new Vec2(0f, 1f)) });

        Assert.Equal(1, predictor.PendingInputCount);
        Assert.True(predictor.TryGetPrediction(out LocalHeroPrediction prediction));
        Assert.Equal(match.Heroes[0].Position.X, prediction.Position.X, 5);
        Assert.Equal(match.Heroes[0].Position.Y, prediction.Position.Y, 5);
    }

    [Fact]
    public void StaleSnapshotsDoNotRewindTheBase()
    {
        LocalHeroPredictor predictor = new LocalHeroPredictor(new MatchConfig(), playerId: 0);
        predictor.Reconcile(Snapshot(10, new Vec2(4f, 0f)));
        predictor.RecordInput(11, new Vec2(1f, 0f));

        predictor.Reconcile(Snapshot(8, new Vec2(-4f, 0f)));

        Assert.True(predictor.TryGetPrediction(out LocalHeroPrediction prediction));
        Assert.Equal(11, prediction.Tick);
        Assert.True(prediction.Position.X > 4f);
    }

    [Fact]
    public void ADeadHeroDoesNotPredictMovement()
    {
        LocalHeroPredictor predictor = new LocalHeroPredictor(new MatchConfig(), playerId: 0);
        Vec2 position = new Vec2(2f, 1f);
        predictor.Reconcile(Snapshot(5, position, health: 0f));
        predictor.RecordInput(6, new Vec2(1f, 0f));

        Assert.True(predictor.TryGetPrediction(out LocalHeroPrediction prediction));
        Assert.Equal(6, prediction.Tick);
        Assert.Equal(position.X, prediction.Position.X);
        Assert.Equal(position.Y, prediction.Position.Y);
        Assert.False(prediction.IsAlive);
    }

    [Fact]
    public void PredictionStaysWithinTheArena()
    {
        MatchConfig config = new MatchConfig();
        LocalHeroPredictor predictor = new LocalHeroPredictor(config, playerId: 0);
        predictor.Reconcile(Snapshot(0, new Vec2(config.ArenaHalfWidth - 0.1f, config.ArenaHalfHeight - 0.1f)));

        for (int tick = 1; tick <= LocalHeroPredictor.MaxPredictedTicks; tick++)
        {
            predictor.RecordInput(tick, new Vec2(1f, 1f));
        }

        Assert.True(predictor.TryGetPrediction(out LocalHeroPrediction prediction));
        Assert.Equal(config.ArenaHalfWidth, prediction.Position.X);
        Assert.Equal(config.ArenaHalfHeight, prediction.Position.Y);
    }

    [Fact]
    public void PredictionIsCappedAndHistoryTrimmed()
    {
        LocalHeroPredictor predictor = new LocalHeroPredictor(new MatchConfig(), playerId: 0);
        predictor.Reconcile(Snapshot(0, Vec2.Zero));

        for (int tick = 1; tick <= 100; tick++)
        {
            predictor.RecordInput(tick, new Vec2(1f, 0f));
        }

        Assert.True(predictor.PendingInputCount <= LocalHeroPredictor.MaxPendingInputs);
        Assert.True(predictor.TryGetPrediction(out LocalHeroPrediction prediction));
        Assert.True(prediction.Tick <= LocalHeroPredictor.MaxPredictedTicks);
    }

    [Fact]
    public void InvalidPlayerIdIsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new LocalHeroPredictor(new MatchConfig(), playerId: -1));
    }

    [Fact]
    public void ResetForgetsAuthorityAndPendingInput()
    {
        LocalHeroPredictor predictor = new LocalHeroPredictor(new MatchConfig(), playerId: 0);
        predictor.Reconcile(Snapshot(4, new Vec2(1f, 1f)));
        predictor.RecordInput(5, Vec2.Zero);

        predictor.Reset();

        Assert.Equal(0, predictor.PendingInputCount);
        Assert.False(predictor.TryGetPrediction(out _));
    }

    private static MatchSnapshot Snapshot(int tick, Vec2 position, float health = 100f)
    {
        return new MatchSnapshot(
            tick,
            0u,
            new[]
            {
                new HeroSnapshot(0, 0, position, Vec2.Zero, health, 0f, 0, 0),
                new HeroSnapshot(1, 1, new Vec2(-position.X, -position.Y), Vec2.Zero, health, 0f, 0, 0)
            });
    }
}
