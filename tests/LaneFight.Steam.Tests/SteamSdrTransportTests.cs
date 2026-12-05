using System;
using System.Collections.Generic;
using LaneFight.Net.Transport;
using LaneFight.Steam;

namespace LaneFight.Steam.Tests;

public class SteamSdrTransportTests
{
    [Fact]
    public void HostAssignsPeerIdsInConnectionOrder()
    {
        FakeRelayEndpoint endpoint = new FakeRelayEndpoint();
        using SteamSdrTransport transport = new SteamSdrTransport(endpoint, () => { });
        List<PeerId> connected = new List<PeerId>();
        transport.PeerConnected += connected.Add;

        endpoint.Connect(100);
        endpoint.Connect(200);

        Assert.Equal(new[] { new PeerId(1), new PeerId(2) }, connected);
    }

    [Fact]
    public void DuplicateConnectionIsIgnored()
    {
        FakeRelayEndpoint endpoint = new FakeRelayEndpoint();
        using SteamSdrTransport transport = new SteamSdrTransport(endpoint, () => { });
        int connected = 0;
        transport.PeerConnected += _ => connected++;

        endpoint.Connect(100);
        endpoint.Connect(100);

        Assert.Equal(1, connected);
    }

    [Fact]
    public void SendRoutesToSteamIdAndCopiesSlice()
    {
        FakeRelayEndpoint endpoint = new FakeRelayEndpoint();
        using SteamSdrTransport transport = new SteamSdrTransport(endpoint, () => { });
        endpoint.Connect(100);

        transport.Send(new PeerId(1), new byte[] { 9, 8, 7, 6 }, 1, 2, DeliveryMode.Reliable);

        SendRecord send = Assert.Single(endpoint.Sends);
        Assert.Equal(100UL, send.Peer);
        Assert.Equal(new byte[] { 8, 7 }, send.Payload);
        Assert.Equal(DeliveryMode.Reliable, send.Mode);
    }

    [Fact]
    public void SendToUnknownPeerThrows()
    {
        FakeRelayEndpoint endpoint = new FakeRelayEndpoint();
        using SteamSdrTransport transport = new SteamSdrTransport(endpoint, () => { });

        Assert.Throws<InvalidOperationException>(
            () => transport.Send(new PeerId(42), new byte[] { 1 }, 0, 1, DeliveryMode.Unreliable));
    }

    [Fact]
    public void InboundMessageIsMappedToPeer()
    {
        FakeRelayEndpoint endpoint = new FakeRelayEndpoint();
        using SteamSdrTransport transport = new SteamSdrTransport(endpoint, () => { });
        endpoint.Connect(100);

        endpoint.Receive(100, new byte[] { 1, 2, 3 });

        Assert.True(transport.TryReceive(out PeerId peer, out byte[] payload, out int length));
        Assert.Equal(new PeerId(1), peer);
        Assert.Equal(new byte[] { 1, 2, 3 }, payload);
        Assert.Equal(3, length);
    }

    [Fact]
    public void UnknownSteamIdMessagesAreIgnored()
    {
        FakeRelayEndpoint endpoint = new FakeRelayEndpoint();
        using SteamSdrTransport transport = new SteamSdrTransport(endpoint, () => { });

        endpoint.Receive(999, new byte[] { 1 });

        Assert.False(transport.TryReceive(out _, out _, out _));
    }

    [Fact]
    public void DisconnectRemovesPeer()
    {
        FakeRelayEndpoint endpoint = new FakeRelayEndpoint();
        using SteamSdrTransport transport = new SteamSdrTransport(endpoint, () => { });
        List<PeerId> disconnected = new List<PeerId>();
        transport.PeerDisconnected += disconnected.Add;
        endpoint.Connect(100);

        endpoint.Disconnect(100);

        Assert.Equal(new[] { new PeerId(1) }, disconnected);
        Assert.Throws<InvalidOperationException>(
            () => transport.Send(new PeerId(1), new byte[] { 1 }, 0, 1, DeliveryMode.Unreliable));
    }

    [Fact]
    public void PingDelegatesToEndpoint()
    {
        FakeRelayEndpoint endpoint = new FakeRelayEndpoint
        {
            PingAvailable = true,
            PingMilliseconds = 37,
        };
        using SteamSdrTransport transport = new SteamSdrTransport(endpoint, () => { });
        endpoint.Connect(100);

        Assert.True(transport.TryGetRoundTripMilliseconds(new PeerId(1), out int milliseconds));
        Assert.Equal(37, milliseconds);
        Assert.False(transport.TryGetRoundTripMilliseconds(new PeerId(2), out _));
    }

    [Fact]
    public void PollPumpsSteamAndEndpoint()
    {
        FakeRelayEndpoint endpoint = new FakeRelayEndpoint();
        int pumps = 0;
        using SteamSdrTransport transport = new SteamSdrTransport(endpoint, () => pumps++);

        transport.Poll();

        Assert.Equal(1, pumps);
        Assert.Equal(1, endpoint.PollCount);
    }

    [Fact]
    public void DisposeDisposesEndpoint()
    {
        FakeRelayEndpoint endpoint = new FakeRelayEndpoint();
        SteamSdrTransport transport = new SteamSdrTransport(endpoint, () => { });

        transport.Dispose();

        Assert.True(endpoint.Disposed);
        Assert.Throws<ObjectDisposedException>(() => transport.Poll());
    }

    [Fact]
    public void ConnectionFailureIsExposed()
    {
        FakeRelayEndpoint endpoint = new FakeRelayEndpoint
        {
            IsConnected = false,
            FailureReason = "same account",
        };
        using SteamSdrTransport transport = new SteamSdrTransport(endpoint, () => { });

        Assert.False(transport.IsConnected);
        Assert.Equal("same account", transport.ConnectionFailure);
    }

    [Fact]
    public void HealthyEndpointHasNoFailure()
    {
        FakeRelayEndpoint endpoint = new FakeRelayEndpoint();
        using SteamSdrTransport transport = new SteamSdrTransport(endpoint, () => { });

        Assert.True(transport.IsConnected);
        Assert.Null(transport.ConnectionFailure);
    }

    private sealed class FakeRelayEndpoint : IRelayEndpoint
    {
        public event Action<ulong>? PeerConnected;

        public event Action<ulong>? PeerDisconnected;

        public event Action<ulong, byte[]>? MessageReceived;

        public List<SendRecord> Sends { get; } = new List<SendRecord>();

        public int PollCount { get; private set; }

        public bool Disposed { get; private set; }

        public bool PingAvailable { get; set; }

        public int PingMilliseconds { get; set; }

        public bool IsConnected { get; set; } = true;

        public string? FailureReason { get; set; }

        public void Poll() => PollCount++;

        public bool Send(ulong peer, byte[] payload, int offset, int length, DeliveryMode mode)
        {
            byte[] copy = new byte[length];
            Array.Copy(payload, offset, copy, 0, length);
            Sends.Add(new SendRecord(peer, copy, mode));
            return true;
        }

        public bool TryGetPing(ulong peer, out int milliseconds)
        {
            milliseconds = PingMilliseconds;
            return PingAvailable;
        }

        public void Dispose() => Disposed = true;

        public void Connect(ulong steamId) => PeerConnected?.Invoke(steamId);

        public void Disconnect(ulong steamId) => PeerDisconnected?.Invoke(steamId);

        public void Receive(ulong steamId, byte[] payload) => MessageReceived?.Invoke(steamId, payload);
    }

    private sealed class SendRecord
    {
        public SendRecord(ulong peer, byte[] payload, DeliveryMode mode)
        {
            Peer = peer;
            Payload = payload;
            Mode = mode;
        }

        public ulong Peer { get; }

        public byte[] Payload { get; }

        public DeliveryMode Mode { get; }
    }
}
