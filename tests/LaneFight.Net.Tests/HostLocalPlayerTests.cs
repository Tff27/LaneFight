using System;
using LaneFight.Core.Math;
using LaneFight.Core.Simulation;
using LaneFight.Host.Network;
using LaneFight.Net.Messages;
using LaneFight.Net.Transport;

namespace LaneFight.Net.Tests;

public class HostLocalPlayerTests
{
    private const uint Seed = 0x5EED1234u;

    [Fact]
    public void ListenHostKeepsSlotZeroForItself()
    {
        using Session session = Session.CreateListenHost();

        session.Host.Tick();
        session.Client.Poll();

        Assert.Equal(0, session.Host.LocalPlayerId);
        Assert.True(session.Host.HasLocalPlayer);
        Assert.True(session.Client.IsAssigned);
        Assert.Equal(1, session.Client.PlayerId);
        Assert.Equal(2, session.Host.ConnectedPlayers);
    }

    [Fact]
    public void DedicatedHostLeavesEverySlotToPeers()
    {
        using Session session = Session.CreateDedicated();

        session.Host.Tick();
        session.Client.Poll();

        Assert.Equal(MessageCodec.UnassignedPlayerId, session.Host.LocalPlayerId);
        Assert.False(session.Host.HasLocalPlayer);
        Assert.Equal(0, session.Client.PlayerId);
        Assert.Equal(1, session.Host.ConnectedPlayers);
    }

    [Fact]
    public void LocalInputMovesOnlyTheHostHero()
    {
        using Session session = Session.CreateListenHost();
        session.Host.Tick();
        session.Client.Poll();

        float localStartX = session.Host.Match.Heroes[session.Host.LocalPlayerId].Position.X;
        float remoteStartX = session.Host.Match.Heroes[session.Client.PlayerId].Position.X;

        session.Host.SubmitLocalInput(new Vec2(1f, 0f), InputButtons.None);
        session.Host.Tick();

        Assert.True(session.Host.Match.Heroes[session.Host.LocalPlayerId].Position.X > localStartX);
        Assert.Equal(remoteStartX, session.Host.Match.Heroes[session.Client.PlayerId].Position.X);
    }

    [Fact]
    public void LocalInputReachesPeersThroughSnapshots()
    {
        using Session session = Session.CreateListenHost();
        session.Host.Tick();
        session.Client.Poll();

        for (int i = 0; i < 5; i++)
        {
            session.Host.SubmitLocalInput(new Vec2(1f, 0f), InputButtons.None);
            session.Host.Tick();
            session.Client.Poll();
        }

        Assert.NotNull(session.Client.LatestSnapshot);
        Assert.Equal(
            session.Host.Match.Heroes[session.Host.LocalPlayerId].Position.X,
            session.Client.LatestSnapshot!.Heroes[session.Host.LocalPlayerId].Position.X);
    }

    [Fact]
    public void LocalInputIsNotCachedBetweenTicks()
    {
        using Session session = Session.CreateListenHost();
        session.Host.Tick();
        session.Client.Poll();

        session.Host.SubmitLocalInput(new Vec2(1f, 0f), InputButtons.None);
        session.Host.Tick();
        float afterInput = session.Host.Match.Heroes[session.Host.LocalPlayerId].Position.X;

        session.Host.Tick();

        Hero hero = session.Host.Match.Heroes[session.Host.LocalPlayerId];
        Assert.Equal(afterInput, hero.Position.X);
        Assert.Equal(0f, hero.Velocity.X);
    }

    [Fact]
    public void LocalInputIsSanitizedLikeRemoteInput()
    {
        using Session session = Session.CreateListenHost();
        session.Host.Tick();
        session.Client.Poll();

        Hero hero = session.Host.Match.Heroes[session.Host.LocalPlayerId];
        float startX = hero.Position.X;

        session.Host.SubmitLocalInput(new Vec2(float.NaN, float.PositiveInfinity), InputButtons.None);
        session.Host.Tick();
        Assert.Equal(startX, hero.Position.X);

        // A move longer than one unit is clamped, so the hero advances by one
        // tick of movement and no further, exactly as a remote input would.
        float beforeClamp = hero.Position.X;
        session.Host.SubmitLocalInput(new Vec2(1000f, 0f), InputButtons.None);
        session.Host.Tick();

        float step = session.Host.Match.Config.HeroMoveSpeed / Match.TickRate;
        Assert.Equal(beforeClamp + step, hero.Position.X, 4);
    }

    [Fact]
    public void DedicatedHostRejectsLocalInput()
    {
        using Session session = Session.CreateDedicated();

        Assert.Throws<InvalidOperationException>(
            () => session.Host.SubmitLocalInput(Vec2.Zero, InputButtons.None));
    }

    [Fact]
    public void LocalSlotMustBeAHeroSlot()
    {
        LoopbackTransport.CreatePair(out LoopbackTransport hostSide, out LoopbackTransport clientSide);
        MatchConfig config = new MatchConfig();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => new NetworkMatchHost(hostSide, config, Seed, config.ExpectedHeroCount));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new NetworkMatchHost(hostSide, config, Seed, -7));

        // Loopback endpoints are paired in memory; keeping them referenced stops the
        // analyser from treating the pair as unused.
        Assert.NotNull(clientSide);
    }

    [Fact]
    public void PeerReconnectReusesItsSlotButNeverTheLocalOne()
    {
        using Session session = Session.CreateListenHost();
        session.Host.Tick();
        session.Client.Poll();
        Assert.Equal(1, session.Client.PlayerId);

        session.ClientTransport.Disconnect();
        session.Host.Tick();
        session.Client.Poll();
        Assert.Equal(1, session.Host.ConnectedPlayers);

        session.ClientTransport.Connect();
        session.Host.Tick();
        session.Client.Poll();

        Assert.True(session.Client.IsAssigned);
        Assert.Equal(1, session.Client.PlayerId);
        Assert.Equal(0, session.Host.LocalPlayerId);
        Assert.Equal(2, session.Host.ConnectedPlayers);
    }

    private sealed class Session : IDisposable
    {
        private Session(
            LoopbackTransport hostTransport,
            LoopbackTransport clientTransport,
            NetworkMatchHost host,
            NetworkMatchClient client)
        {
            HostTransport = hostTransport;
            ClientTransport = clientTransport;
            Host = host;
            Client = client;
        }

        public LoopbackTransport HostTransport { get; }

        public LoopbackTransport ClientTransport { get; }

        public NetworkMatchHost Host { get; }

        public NetworkMatchClient Client { get; }

        public static Session CreateListenHost() => Create(localPlayerId: 0);

        public static Session CreateDedicated() => Create(MessageCodec.UnassignedPlayerId);

        private static Session Create(int localPlayerId)
        {
            LoopbackTransport.CreatePair(out LoopbackTransport hostTransport, out LoopbackTransport clientTransport);
            NetworkMatchHost host = new NetworkMatchHost(hostTransport, new MatchConfig(), Seed, localPlayerId);
            NetworkMatchClient client = new NetworkMatchClient(clientTransport);
            clientTransport.Connect();
            return new Session(hostTransport, clientTransport, host, client);
        }

        public void Dispose()
        {
            Client.Dispose();
            Host.Dispose();
        }
    }
}
