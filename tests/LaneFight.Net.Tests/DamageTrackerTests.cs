using System;
using LaneFight.Core.Math;
using LaneFight.Core.Snapshots;
using LaneFight.Host.Network;

namespace LaneFight.Net.Tests;

public class DamageTrackerTests
{
    [Fact]
    public void FirstSnapshotOnlyEstablishesABaseline()
    {
        DamageTracker tracker = new DamageTracker();
        tracker.Observe(Snapshot(1, 100f));

        Assert.False(tracker.TryDequeue(out _));
    }

    [Fact]
    public void HealthDropBecomesADamageEvent()
    {
        DamageTracker tracker = new DamageTracker();
        tracker.Observe(Snapshot(1, 100f));
        tracker.Observe(Snapshot(2, 80f));

        Assert.True(tracker.TryDequeue(out DamageEvent damage));
        Assert.Equal(0, damage.HeroId);
        Assert.Equal(20f, damage.Amount);
        Assert.Equal(2, damage.Tick);
        Assert.False(damage.Killed);
        Assert.False(tracker.TryDequeue(out _));
    }

    [Fact]
    public void UnchangedHealthEmitsNothing()
    {
        DamageTracker tracker = new DamageTracker();
        tracker.Observe(Snapshot(1, 100f));
        tracker.Observe(Snapshot(2, 100f));

        Assert.False(tracker.TryDequeue(out _));
    }

    [Fact]
    public void DeathIsFlaggedOnTheKillingBlowOnly()
    {
        DamageTracker tracker = new DamageTracker();
        tracker.Observe(Snapshot(1, 100f));
        tracker.Observe(Snapshot(2, 0f));

        Assert.True(tracker.TryDequeue(out DamageEvent killing));
        Assert.True(killing.Killed);
        Assert.Equal(100f, killing.Amount);

        // Dead heroes do not lose more health, so no repeat event.
        tracker.Observe(Snapshot(3, 0f));
        Assert.False(tracker.TryDequeue(out _));
    }

    [Fact]
    public void HealingIsNotReportedAsDamage()
    {
        DamageTracker tracker = new DamageTracker();
        tracker.Observe(Snapshot(1, 40f));
        tracker.Observe(Snapshot(2, 70f));

        Assert.False(tracker.TryDequeue(out _));
    }

    [Fact]
    public void StaleAndDuplicateSnapshotsAreIgnored()
    {
        DamageTracker tracker = new DamageTracker();
        tracker.Observe(Snapshot(5, 100f));
        tracker.Observe(Snapshot(6, 90f));

        Assert.True(tracker.TryDequeue(out DamageEvent first));
        Assert.Equal(10f, first.Amount);

        tracker.Observe(Snapshot(6, 90f));
        tracker.Observe(Snapshot(4, 50f));

        Assert.False(tracker.TryDequeue(out _));
    }

    [Fact]
    public void HeroesAreTrackedIndependently()
    {
        DamageTracker tracker = new DamageTracker();
        tracker.Observe(Snapshot(1, healthA: 100f, healthB: 100f));
        tracker.Observe(Snapshot(2, healthA: 80f, healthB: 100f));
        tracker.Observe(Snapshot(3, healthA: 80f, healthB: 60f));

        Assert.True(tracker.TryDequeue(out DamageEvent a));
        Assert.Equal(0, a.HeroId);
        Assert.Equal(20f, a.Amount);

        Assert.True(tracker.TryDequeue(out DamageEvent b));
        Assert.Equal(1, b.HeroId);
        Assert.Equal(40f, b.Amount);

        Assert.False(tracker.TryDequeue(out _));
    }

    [Fact]
    public void ResetForgetsTheBaseline()
    {
        DamageTracker tracker = new DamageTracker();
        tracker.Observe(Snapshot(1, 100f));
        tracker.Observe(Snapshot(2, 90f));
        tracker.TryDequeue(out _);

        tracker.Reset();
        tracker.Observe(Snapshot(3, 10f));

        Assert.False(tracker.TryDequeue(out _));
    }

    private static MatchSnapshot Snapshot(int tick, float healthA, float healthB = 100f)
    {
        return new MatchSnapshot(
            tick,
            0u,
            new[]
            {
                new HeroSnapshot(0, 0, Vec2.Zero, Vec2.Zero, healthA, 0f, 0, 0),
                new HeroSnapshot(1, 1, Vec2.Zero, Vec2.Zero, healthB, 0f, 0, 0)
            });
    }
}
