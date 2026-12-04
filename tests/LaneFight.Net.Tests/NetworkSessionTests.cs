using System;
using LaneFight.Core.Math;
using LaneFight.Core.Simulation;
using LaneFight.Host.Network;
using LaneFight.Net.Messages;
using LaneFight.Net.Transport;

namespace LaneFight.Net.Tests;

public class NetworkSessionTests
{
    private const uint Seed = 0x1A2B3C4Du;

    [Fact]
    public void ClientReceivesWelcomeAndSnapshots()
    {
        using Session session = Session.Create();

        session.Host.Tick();
        session.Client.Poll();

        Assert.True(session.Client.IsConnected);
        Assert.True(session.Client.IsAssigned);
        Assert.Equal(0, session.Client.PlayerId);
        Assert.Equal(session.Host.Match.Tick, session.Client.Tick);
        Assert.NotNull(session.Client.LatestSnapshot);
        Assert.Equal(session.Host.Match.Tick, session.Client.LatestSnapshot!.Tick);
        Assert.Equal(session.Host.Match.Heroes.Count, session.Client.LatestSnapshot.Heroes.Length);
        Assert.Equal(Match.TickRate, session.Client.TickRate);
        Assert.Equal(Seed, session.Client.Seed);
    }

    [Fact]
    public void ClientInputMovesHeroOnHost()
    {
        using Session session = Session.Create();
        session.Host.Tick();
        session.Client.Poll();
        float startX = session.Host.Match.Heroes[0].Position.X;

        session.Client.SendInput(new Vec2(1f, 0f), InputButtons.None);
        session.Host.Tick();
        session.Client.Poll();

        Assert.True(session.Host.Match.Heroes[0].Position.X > startX);
        Assert.Equal(session.Host.Match.Tick, session.Client.LatestSnapshot!.Tick);
    }

    [Fact]
    public void MalformedPacketIsIgnored()
    {
        using Session session = Session.Create();
        session.Host.Tick();
        session.Client.Poll();
        float startX = session.Host.Match.Heroes[0].Position.X;

        byte[] garbage = { 0xFE, 0x01, 0x02, 0x03, 0x04 };
        session.ClientTransport.Send(session.HostTransport.LocalPeerId, garbage, 0, garbage.Length, DeliveryMode.Unreliable);

        session.Host.Tick();

        Assert.Equal(startX, session.Host.Match.Heroes[0].Position.X);
    }

    [Fact]
    public void SpoofedPlayerIdIsIgnored()
    {
        using Session session = Session.Create();
        session.Host.Tick();
        session.Client.Poll();
        float startX = session.Host.Match.Heroes[0].Position.X;

        byte[] buffer = new byte[MessageCodec.InputSize];
        int length = MessageCodec.WriteInput(
            buffer,
            new InputMessage(3, 0, new Vec2(1f, 0f), InputButtons.None));
        session.ClientTransport.Send(session.HostTransport.LocalPeerId, buffer, 0, length, DeliveryMode.Unreliable);

        session.Host.Tick();

        Assert.Equal(startX, session.Host.Match.Heroes[0].Position.X);
    }

    [Fact]
    public void DisconnectRemovesPlayer()
    {
        using Session session = Session.Create();
        session.Host.Tick();
        session.Client.Poll();
        Assert.Equal(1, session.Host.ConnectedPlayers);

        session.ClientTransport.Disconnect();
        session.Host.Tick();

        Assert.Equal(0, session.Host.ConnectedPlayers);
        Assert.False(session.Client.IsConnected);
        Assert.False(session.Client.IsAssigned);
        Assert.Null(session.Client.LatestSnapshot);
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

        public static Session Create()
        {
            LoopbackTransport.CreatePair(out LoopbackTransport hostTransport, out LoopbackTransport clientTransport);
            NetworkMatchHost host = new NetworkMatchHost(hostTransport, new MatchConfig(), Seed);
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
