using System;
using LaneFight.Core.Math;
using LaneFight.Core.Snapshots;
using LaneFight.Host.Network;

namespace LaneFight.Net.Tests;

public class SnapshotTimelineTests
{
    [Fact]
    public void EmptyTimelineCannotSample()
    {
        SnapshotTimeline timeline = new SnapshotTimeline();

        Assert.Equal(0, timeline.Count);
        Assert.Equal(-1, timeline.NewestTick);
        Assert.Equal(-1, timeline.OldestTick);
        Assert.False(timeline.Sample());
    }

    [Fact]
    public void FirstSnapshotIsRenderedImmediately()
    {
        SnapshotTimeline timeline = new SnapshotTimeline();
        timeline.Add(Snapshot(20, x: 3f));

        Assert.True(timeline.Sample(20f));
        Assert.Equal(3f, timeline.GetHero(0).Position.X);
    }

    [Fact]
    public void PositionsAreInterpolatedBetweenSnapshots()
    {
        SnapshotTimeline timeline = new SnapshotTimeline();
        timeline.Add(Snapshot(10, x: 0f));
        timeline.Add(Snapshot(11, x: 1f));

        timeline.Sample(10.25f);
        Assert.Equal(0.25f, timeline.GetHero(0).Position.X, 5);

        timeline.Sample(10.5f);
        Assert.Equal(0.5f, timeline.GetHero(0).Position.X, 5);

        timeline.Sample(10.99f);
        Assert.Equal(0.99f, timeline.GetHero(0).Position.X, 4);
    }

    [Fact]
    public void DroppedSnapshotsAreBridgedInsteadOfJumped()
    {
        SnapshotTimeline timeline = new SnapshotTimeline();
        timeline.Add(Snapshot(10, x: 0f));
        timeline.Add(Snapshot(14, x: 2f));

        timeline.Sample(12f);

        Assert.Equal(1f, timeline.GetHero(0).Position.X, 5);
    }

    [Fact]
    public void SamplingOutsideTheBufferClamps()
    {
        SnapshotTimeline timeline = new SnapshotTimeline();
        timeline.Add(Snapshot(10, x: 0f));
        timeline.Add(Snapshot(11, x: 1f));

        timeline.Sample(-50f);
        Assert.Equal(0f, timeline.GetHero(0).Position.X);

        timeline.Sample(500f);
        Assert.Equal(1f, timeline.GetHero(0).Position.X);
    }

    [Fact]
    public void StaleAndDuplicateSnapshotsAreIgnored()
    {
        SnapshotTimeline timeline = new SnapshotTimeline();
        timeline.Add(Snapshot(10, x: 0f));
        timeline.Add(Snapshot(12, x: 2f));

        Assert.False(timeline.Add(Snapshot(11, x: 9f)));
        Assert.False(timeline.Add(Snapshot(12, x: 9f)));

        Assert.Equal(2, timeline.Count);
        timeline.Sample(11f);
        Assert.Equal(1f, timeline.GetHero(0).Position.X, 5);
    }

    [Fact]
    public void OldSnapshotsAreDroppedAtCapacity()
    {
        SnapshotTimeline timeline = new SnapshotTimeline(capacity: 3);
        for (int tick = 1; tick <= 10; tick++)
        {
            timeline.Add(Snapshot(tick, x: tick));
        }

        Assert.Equal(3, timeline.Count);
        Assert.Equal(8, timeline.OldestTick);
        Assert.Equal(10, timeline.NewestTick);

        timeline.Sample(9f);
        Assert.Equal(9f, timeline.GetHero(0).Position.X, 5);
    }

    [Fact]
    public void HealthIsInterpolatedAndCountersComeFromTheNewestSnapshot()
    {
        SnapshotTimeline timeline = new SnapshotTimeline();
        timeline.Add(Snapshot(0, x: 0f, health: 100f, kills: 0));
        timeline.Add(Snapshot(2, x: 0f, health: 60f, kills: 1));

        timeline.Sample(1f);

        InterpolatedHero hero = timeline.GetHero(0);
        Assert.Equal(80f, hero.Health, 5);
        Assert.Equal(1, hero.Kills);
        Assert.True(hero.IsAlive);

        timeline.Sample(2f);
        Assert.Equal(1, timeline.GetHero(0).Kills);
    }

    [Fact]
    public void DeathIsSnappedInsteadOfInterpolated()
    {
        SnapshotTimeline timeline = new SnapshotTimeline();
        timeline.Add(Snapshot(0, x: 0f, health: 100f));
        timeline.Add(Snapshot(2, x: 2f, health: 0f));

        timeline.Sample(1f);

        InterpolatedHero hero = timeline.GetHero(0);
        Assert.Equal(0f, hero.Health);
        Assert.False(hero.IsAlive);

        // Position keeps moving toward the death spot while the hero is hidden.
        Assert.Equal(1f, hero.Position.X, 5);
    }

    [Fact]
    public void AdvancePlaysBackFasterWhenBehindTheCursor()
    {
        SnapshotTimeline timeline = new SnapshotTimeline(interpolationDelayTicks: 2);
        timeline.Add(Snapshot(0, x: 0f));
        timeline.Add(Snapshot(100, x: 0f));

        // The cursor starts at tick 0 while the target is tick 98, so playback runs
        // at the +15% catch-up rate instead of real time.
        timeline.Advance(0.1f);

        Assert.Equal(0.1f * LaneFight.Core.Simulation.Match.TickRate * 1.15f, timeline.RenderTick, 4);
    }

    [Fact]
    public void AdvanceNeverExtrapolatesPastTheNewestSnapshot()
    {
        SnapshotTimeline timeline = new SnapshotTimeline();
        timeline.Add(Snapshot(4, x: 0f));

        for (int frame = 0; frame < 600; frame++)
        {
            timeline.Advance(1f / 60f);
        }

        Assert.Equal(4f, timeline.RenderTick, 3);
    }

    [Fact]
    public void AdvanceSettlesBehindTheNewestSnapshot()
    {
        // Snapshots arrive at 30 Hz while the view renders at 60 Hz, the real
        // ratio in the Unity client. The cursor should settle about one
        // interpolation delay behind the newest snapshot and stay there.
        SnapshotTimeline timeline = new SnapshotTimeline(interpolationDelayTicks: 2);

        for (int frame = 0; frame < 600; frame++)
        {
            if (frame % 2 == 0)
            {
                timeline.Add(Snapshot(frame / 2, x: frame / 2));
            }

            timeline.Advance(1f / 60f);
        }

        int newest = timeline.NewestTick;
        Assert.InRange(timeline.RenderTick, newest - 3f, newest - 1f);
        Assert.True(timeline.Sample());
        Assert.InRange(timeline.GetHero(0).Position.X, newest - 4f, newest);
    }

    [Fact]
    public void AdvanceIgnoresNonFiniteOrNegativeDeltas()
    {
        SnapshotTimeline timeline = new SnapshotTimeline();
        timeline.Add(Snapshot(10, x: 0f));
        float start = timeline.RenderTick;

        timeline.Advance(float.NaN);
        timeline.Advance(float.PositiveInfinity);
        timeline.Advance(-1f);

        Assert.Equal(start, timeline.RenderTick);
    }

    [Fact]
    public void ClearResetsTheCursor()
    {
        SnapshotTimeline timeline = new SnapshotTimeline();
        timeline.Add(Snapshot(10, x: 0f));
        timeline.Sample(10f);

        timeline.Clear();

        Assert.Equal(0, timeline.Count);
        Assert.Equal(0f, timeline.RenderTick);
        Assert.Equal(0, timeline.HeroCount);
        Assert.False(timeline.Sample());
    }

    [Fact]
    public void CapacityAndDelayAreValidated()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SnapshotTimeline(capacity: 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SnapshotTimeline(interpolationDelayTicks: -1));
    }

    [Fact]
    public void GetHeroRejectsOutOfRangeIndexes()
    {
        SnapshotTimeline timeline = new SnapshotTimeline();
        timeline.Add(Snapshot(0, x: 0f));
        timeline.Sample(0f);

        Assert.Throws<ArgumentOutOfRangeException>(() => timeline.GetHero(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => timeline.GetHero(-1));
    }

    private static MatchSnapshot Snapshot(int tick, float x, float health = 100f, int kills = 0)
    {
        return new MatchSnapshot(
            tick,
            0u,
            new[]
            {
                new HeroSnapshot(0, 0, new Vec2(x, 0f), Vec2.Zero, health, 0f, kills, 0)
            });
    }
}
