using System;
using System.Collections.Generic;
using LiteNetLib;

namespace LaneFight.Net.Transport
{
    /// <summary>
    /// UDP transport backed by LiteNetLib. The server assigns peer ids starting at
    /// 1; a client always sees the server as peer 0.
    /// </summary>
    public sealed class LiteNetLibTransport : ITransport, IDisposable
    {
        private const string ConnectionKey = "lanefight";
        private const int ServerPeerId = 0;

        private readonly EventBasedNetListener _listener;
        private readonly NetManager _manager;
        private readonly Dictionary<NetPeer, PeerId> _peerIds = new Dictionary<NetPeer, PeerId>();
        private readonly Dictionary<PeerId, NetPeer> _peers = new Dictionary<PeerId, NetPeer>();
        private readonly Queue<ReceivedPacket> _inbox = new Queue<ReceivedPacket>();

        private int _nextPeerId = 1;
        private bool _isServer;
        private bool _disposed;

        public LiteNetLibTransport()
        {
            _listener = new EventBasedNetListener();
            _manager = new NetManager(_listener);

            _listener.PeerConnectedEvent += OnPeerConnected;
            _listener.PeerDisconnectedEvent += OnPeerDisconnected;
            _listener.NetworkReceiveEvent += OnNetworkReceive;
            _listener.ConnectionRequestEvent += OnConnectionRequest;
        }

        public event Action<PeerId>? PeerConnected;

        public event Action<PeerId>? PeerDisconnected;

        public int LocalPort => _manager.LocalPort;

        public void StartServer(int port)
        {
            ThrowIfDisposed();

            if (!_manager.Start(port))
            {
                throw new InvalidOperationException("Could not start UDP listener on port " + port + ".");
            }

            _isServer = true;
        }

        public void Connect(string host, int port)
        {
            ThrowIfDisposed();

            if (!_manager.Start())
            {
                throw new InvalidOperationException("Could not start the UDP socket.");
            }

            _isServer = false;
            _manager.Connect(host, port, ConnectionKey);
        }

        public void Poll()
        {
            ThrowIfDisposed();
            _manager.PollEvents();
        }

        public void Send(PeerId peer, byte[] payload, int offset, int length, DeliveryMode mode)
        {
            ThrowIfDisposed();

            if (!_peers.TryGetValue(peer, out NetPeer? netPeer))
            {
                throw new InvalidOperationException("Unknown peer " + peer + ".");
            }

            DeliveryMethod delivery = mode == DeliveryMode.Reliable
                ? DeliveryMethod.ReliableOrdered
                : DeliveryMethod.Unreliable;

            netPeer.Send(payload, offset, length, delivery);
        }

        public bool TryReceive(out PeerId peer, out byte[] payload, out int length)
        {
            if (_inbox.Count == 0)
            {
                peer = default;
                payload = Array.Empty<byte>();
                length = 0;
                return false;
            }

            ReceivedPacket packet = _inbox.Dequeue();
            peer = packet.From;
            payload = packet.Payload;
            length = packet.Payload.Length;
            return true;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _manager.Stop();
        }

        private void OnConnectionRequest(ConnectionRequest request) => request.AcceptIfKey(ConnectionKey);

        private void OnPeerConnected(NetPeer peer)
        {
            PeerId peerId = _isServer ? new PeerId(_nextPeerId++) : new PeerId(ServerPeerId);
            _peerIds[peer] = peerId;
            _peers[peerId] = peer;
            PeerConnected?.Invoke(peerId);
        }

        private void OnPeerDisconnected(NetPeer peer, DisconnectInfo disconnectInfo)
        {
            if (!_peerIds.TryGetValue(peer, out PeerId peerId))
            {
                return;
            }

            _peerIds.Remove(peer);
            _peers.Remove(peerId);
            PeerDisconnected?.Invoke(peerId);
        }

        private void OnNetworkReceive(NetPeer peer, NetPacketReader reader, byte channel, DeliveryMethod deliveryMethod)
        {
            if (!_peerIds.TryGetValue(peer, out PeerId peerId))
            {
                return;
            }

            byte[] payload = reader.GetRemainingBytes();
            reader.Recycle();
            _inbox.Enqueue(new ReceivedPacket(peerId, payload));
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(LiteNetLibTransport));
            }
        }

        private readonly struct ReceivedPacket
        {
            public ReceivedPacket(PeerId from, byte[] payload)
            {
                From = from;
                Payload = payload;
            }

            public PeerId From { get; }

            public byte[] Payload { get; }
        }
    }
}
