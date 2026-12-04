using System;
using System.IO;
using LaneFight.Core.Math;
using LaneFight.Core.Simulation;
using LaneFight.Core.Snapshots;

namespace LaneFight.Core.Tests;

public class SnapshotTests
{
    [Fact]
    public void Snapshot_RoundTripsThroughBinaryFormat()
    {
        Match match = new Match(TestWorld.CreateConfig(), 1234u);
        for (int tick = 0; tick < 60; tick++)
        {
            match.Step(TestWorld.ScriptedInputs(tick, match.Heroes.Count));
        }

        MatchSnapshot original = match.CreateSnapshot();
        byte[] buffer = new byte[SnapshotWriter.MaxSizeFor(original.Heroes.Length)];
        int length = SnapshotWriter.Write(original, buffer);

        MatchSnapshot read = SnapshotReader.Read(buffer, length);

        Assert.Equal(original.Tick, read.Tick);
        Assert.Equal(original.RngState, read.RngState);
        Assert.Equal(original.Heroes.Length, read.Heroes.Length);

        byte[] reencoded = new byte[buffer.Length];
        int reencodedLength = SnapshotWriter.Write(read, reencoded);
        Assert.Equal(length, reencodedLength);

        for (int i = 0; i < length; i++)
        {
            Assert.Equal(buffer[i], reencoded[i]);
        }
    }

    [Fact]
    public void SnapshotHash_IsStableForIdenticalBytes()
    {
        Match match = new Match(TestWorld.CreateConfig(), 42u);
        match.Step(TestWorld.ScriptedInputs(0, match.Heroes.Count));

        byte[] first = new byte[SnapshotWriter.MaxSizeFor(match.Heroes.Count)];
        byte[] second = new byte[SnapshotWriter.MaxSizeFor(match.Heroes.Count)];
        int firstLength = SnapshotWriter.Write(match.CreateSnapshot(), first);
        int secondLength = SnapshotWriter.Write(match.CreateSnapshot(), second);

        Assert.Equal(firstLength, secondLength);
        Assert.Equal(SnapshotHash.Compute(first, firstLength), SnapshotHash.Compute(second, secondLength));
    }

    [Fact]
    public void SnapshotReader_RejectsWrongMagic()
    {
        byte[] buffer = WriteSingleHeroSnapshot();
        buffer[0] ^= 0xFF;

        Assert.Throws<InvalidDataException>(() => SnapshotReader.Read(buffer, buffer.Length));
    }

    [Fact]
    public void SnapshotReader_RejectsTruncatedData()
    {
        byte[] buffer = WriteSingleHeroSnapshot();

        Assert.Throws<InvalidDataException>(() => SnapshotReader.Read(buffer, buffer.Length - 1));
    }

    private static byte[] WriteSingleHeroSnapshot()
    {
        MatchSnapshot snapshot = new MatchSnapshot(
            7,
            123u,
            new[]
            {
                new HeroSnapshot(0, 0, new Vec2(1f, 2f), new Vec2(3f, 4f), 90f, 0.25f, 1, 2)
            });

        byte[] buffer = new byte[SnapshotWriter.MaxSizeFor(snapshot.Heroes.Length)];
        int length = SnapshotWriter.Write(snapshot, buffer);
        Assert.Equal(buffer.Length, length);
        return buffer;
    }
}
