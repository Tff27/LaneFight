using System;
using LaneFight.Net.Transport;

namespace LaneFight.Net.Tests;

public class LoopbackTransportTests
{
    [Fact]
    public void PairDeliversCopies()
    {
        LoopbackTransport.CreatePair(out LoopbackTransport host, out LoopbackTransport client);
        host.Connect();
        byte[] payload = { 1, 2, 3 };

        client.Send(host.LocalPeerId, payload, 0, payload.Length, DeliveryMode.Unreliable);
        payload[0] = 9;

        Assert.True(host.TryReceive(out PeerId from, out byte[] received, out int length));
        Assert.Equal(client.LocalPeerId, from);
        Assert.Equal(3, length);
        Assert.Equal(new byte[] { 1, 2, 3 }, received);
    }

    [Fact]
    public void ConnectRaisesEventsOnBothEnds()
    {
        LoopbackTransport.CreatePair(out LoopbackTransport host, out LoopbackTransport client);
        PeerId hostSaw = default;
        PeerId clientSaw = default;
        host.PeerConnected += peer => hostSaw = peer;
        client.PeerConnected += peer => clientSaw = peer;

        client.Connect();

        Assert.Equal(client.LocalPeerId, hostSaw);
        Assert.Equal(host.LocalPeerId, clientSaw);
    }

    [Fact]
    public void DisconnectRaisesEventsOnBothEnds()
    {
        LoopbackTransport.CreatePair(out LoopbackTransport host, out LoopbackTransport client);
        int hostEvents = 0;
        int clientEvents = 0;
        host.PeerDisconnected += _ => hostEvents++;
        client.PeerDisconnected += _ => clientEvents++;
        host.Connect();

        client.Disconnect();

        Assert.Equal(1, hostEvents);
        Assert.Equal(1, clientEvents);
    }

    [Fact]
    public void SendingWhileDisconnectedThrows()
    {
        LoopbackTransport.CreatePair(out LoopbackTransport host, out LoopbackTransport client);

        Assert.Throws<InvalidOperationException>(
            () => client.Send(host.LocalPeerId, new byte[] { 1 }, 0, 1, DeliveryMode.Reliable));
    }

    [Fact]
    public void SendingToUnknownPeerThrows()
    {
        LoopbackTransport.CreatePair(out LoopbackTransport host, out LoopbackTransport client);
        host.Connect();

        Assert.Throws<InvalidOperationException>(
            () => client.Send(new PeerId(99), new byte[] { 1 }, 0, 1, DeliveryMode.Reliable));
    }

    [Fact]
    public void ReceiveOnEmptyInboxReturnsFalse()
    {
        LoopbackTransport.CreatePair(out LoopbackTransport host, out LoopbackTransport client);
        host.Connect();

        Assert.False(client.TryReceive(out _, out _, out _));
    }
}
