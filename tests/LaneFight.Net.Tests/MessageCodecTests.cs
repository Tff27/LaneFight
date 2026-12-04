using System;
using LaneFight.Core.Math;
using LaneFight.Core.Simulation;
using LaneFight.Core.Snapshots;
using LaneFight.Net;
using LaneFight.Net.Messages;

namespace LaneFight.Net.Tests;

public class MessageCodecTests
{
    [Fact]
    public void HelloRoundTrips()
    {
        byte[] buffer = new byte[MessageCodec.HelloSize];

        int length = MessageCodec.WriteHello(buffer);

        Assert.Equal(MessageCodec.HelloSize, length);
        Assert.True(MessageCodec.TryReadHello(buffer, 0, length, out HelloMessage hello));
        Assert.Equal(Protocol.Version, hello.ProtocolVersion);
    }

    [Fact]
    public void WelcomeRoundTrips()
    {
        byte[] buffer = new byte[MessageCodec.WelcomeSize];
        WelcomeMessage expected = new WelcomeMessage(3, Match.TickRate, 0xDEADBEEFu, 4, 1234);

        int length = MessageCodec.WriteWelcome(buffer, expected);

        Assert.Equal(MessageCodec.WelcomeSize, length);
        Assert.True(MessageCodec.TryReadWelcome(buffer, 0, length, out WelcomeMessage actual));
        Assert.Equal(expected.PlayerId, actual.PlayerId);
        Assert.Equal(expected.TickRate, actual.TickRate);
        Assert.Equal(expected.Seed, actual.Seed);
        Assert.Equal(expected.HeroCount, actual.HeroCount);
        Assert.Equal(expected.Tick, actual.Tick);
    }

    [Fact]
    public void InputRoundTrips()
    {
        byte[] buffer = new byte[MessageCodec.InputSize];
        InputMessage expected = new InputMessage(
            2,
            77,
            new Vec2(0.25f, -0.5f),
            InputButtons.BasicAttack | InputButtons.Ability1);

        int length = MessageCodec.WriteInput(buffer, expected);

        Assert.Equal(MessageCodec.InputSize, length);
        Assert.True(MessageCodec.TryReadInput(buffer, 0, length, out InputMessage actual));
        Assert.Equal(expected.PlayerId, actual.PlayerId);
        Assert.Equal(expected.Tick, actual.Tick);
        Assert.Equal(expected.Move, actual.Move);
        Assert.Equal(expected.Buttons, actual.Buttons);
    }

    [Fact]
    public void SnapshotRoundTrips()
    {
        Match match = new Match(new MatchConfig(), 0x1A2B3C4Du);
        match.Step(Array.Empty<PlayerInput>());
        MatchSnapshot expected = match.CreateSnapshot();
        byte[] buffer = new byte[MessageCodec.MaxSnapshotSize(expected.Heroes.Length)];

        int length = MessageCodec.WriteSnapshot(buffer, expected);

        Assert.Equal(1 + SnapshotWriter.MaxSizeFor(expected.Heroes.Length), length);
        Assert.True(MessageCodec.TryReadSnapshot(buffer, 0, length, out MatchSnapshot? actual));
        Assert.NotNull(actual);
        Assert.Equal(expected.Tick, actual!.Tick);
        Assert.Equal(expected.RngState, actual.RngState);
        Assert.Equal(expected.Heroes.Length, actual.Heroes.Length);
        Assert.Equal(expected.Heroes[0].Position, actual.Heroes[0].Position);
    }

    [Fact]
    public void SnapshotCanStartAtAnOffset()
    {
        Match match = new Match(new MatchConfig(), 1u);
        MatchSnapshot expected = match.CreateSnapshot();
        int snapshotLength = SnapshotWriter.MaxSizeFor(expected.Heroes.Length);
        byte[] message = new byte[1 + snapshotLength];

        int length = MessageCodec.WriteSnapshot(message, expected);
        byte[] padded = new byte[message.Length + 7];
        Array.Copy(message, 0, padded, 7, message.Length);

        Assert.True(MessageCodec.TryReadSnapshot(padded, 7, length, out MatchSnapshot? actual));
        Assert.NotNull(actual);
        Assert.Equal(expected.Tick, actual!.Tick);
    }

    [Fact]
    public void TruncatedInputIsRejected()
    {
        byte[] buffer = new byte[MessageCodec.InputSize];
        int length = MessageCodec.WriteInput(buffer, new InputMessage(0, 1, Vec2.Zero, InputButtons.None));

        Assert.False(MessageCodec.TryReadInput(buffer, 0, length - 1, out _));
    }

    [Fact]
    public void WrongMessageTypeIsRejected()
    {
        byte[] buffer = new byte[MessageCodec.HelloSize];
        int length = MessageCodec.WriteHello(buffer);

        Assert.False(MessageCodec.TryReadInput(buffer, 0, length, out _));
        Assert.False(MessageCodec.TryReadWelcome(buffer, 0, length, out _));
        Assert.False(MessageCodec.TryReadSnapshot(buffer, 0, length, out _));
    }

    [Fact]
    public void CorruptSnapshotIsRejected()
    {
        byte[] buffer = new byte[MessageCodec.MaxSnapshotSize(new MatchConfig().ExpectedHeroCount)];
        buffer[0] = (byte)MessageType.Snapshot;

        Assert.False(MessageCodec.TryReadSnapshot(buffer, 0, buffer.Length, out _));
    }

    [Fact]
    public void UnknownTypeDoesNotThrow()
    {
        byte[] buffer = { 0xFF, 0x00 };

        Assert.Equal(MessageType.Unknown, MessageCodec.ReadType(buffer, 0, buffer.Length));
        Assert.Equal(MessageType.Unknown, MessageCodec.ReadType(null, 0, 0));
    }
}
