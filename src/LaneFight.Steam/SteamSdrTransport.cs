using System;
using System.Collections.Generic;
using LaneFight.Net.Transport;

namespace LaneFight.Steam
{
    /// <summary>
    /// <see cref="ITransport"/> over Steam's relay network (SDR). The host opens a
    /// relay socket and assigns peer ids in connection order; the client sees the
    /// host as peer 1. Steam callbacks are pumped by <see cref="Poll"/> so the
    /// host and client loops keep their existing shape.
    /// </summary>
    public sealed class SteamSdrTransport : ITransport, IPeerMetrics, IDisposable
    {
        private readonly IRelayEndpoint _endpoint;
        private readonly Action _pumpSteam;
        private readonly Dictionary<ulong, PeerId> _peerBySteamId = new Dictionary<ulong, PeerId>();
        private readonly Dictionary<PeerId, ulong> _steamIdByPeer = new Dictionary<PeerId, ulong>();
        private readonly Queue<ReceivedPacket> _inbox = new Queue<ReceivedPacket>();

        private int _nextPeerId = 1;
        private bool _disposed;

        internal SteamSdrTransport(IRelayEndpoint endpoint, Action pumpSteam)
        {
            _endpoint = endpoint ?? throw new ArgumentNullException(nameof(endpoint));
            _pumpSteam = pumpSteam ?? throw new ArgumentNullException(nameof(pumpSteam));

            _endpoint.PeerConnected += OnPeerConnected;
            _endpoint.PeerDisconnected += OnPeerDisconnected;
            _endpoint.MessageReceived += OnMessageReceived;
        }

        public event Action<PeerId>? PeerConnected;

        public event Action<PeerId>? PeerDisconnected;

        /// <summary>
        /// True when the underlying endpoint can send. For a host this means the
        /// relay socket is open; for a client it means the host connection completed.
        /// </summary>
        public bool IsConnected => !_disposed && _endpoint.IsConnected;

        /// <summary>
        /// Actionable text when the endpoint failed to connect or was closed, or
        /// null while healthy.
        /// </summary>
        public string? ConnectionFailure => _disposed ? null : _endpoint.FailureReason;

        public static SteamSdrTransport CreateHost(
            SteamSession session,
            int virtualPort = SteamApp.DefaultVirtualPort)
        {
            if (session == null)
            {
                throw new ArgumentNullException(nameof(session));
            }

            return new SteamSdrTransport(new RelayHostEndpoint(virtualPort), session.Pump);
        }

        public static SteamSdrTransport CreateClient(
            SteamSession session,
            ulong hostSteamId,
            int virtualPort = SteamApp.DefaultVirtualPort)
        {
            if (session == null)
            {
                throw new ArgumentNullException(nameof(session));
            }

            if (hostSteamId == 0)
            {
                throw new ArgumentOutOfRangeException(nameof(hostSteamId));
            }

            return new SteamSdrTransport(
                new RelayClientEndpoint(hostSteamId, virtualPort),
                session.Pump);
        }

        public void Poll()
        {
            ThrowIfDisposed();
            _pumpSteam();
            _endpoint.Poll();
        }

        public void Send(PeerId peer, byte[] payload, int offset, int length, DeliveryMode mode)
        {
            ThrowIfDisposed();

            if (payload == null)
            {
                throw new ArgumentNullException(nameof(payload));
            }

            if (offset < 0 || length < 0 || offset + length > payload.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(offset));
            }

            if (!_steamIdByPeer.TryGetValue(peer, out ulong steamId))
            {
                throw new InvalidOperationException("Unknown peer " + peer + ".");
            }

            _endpoint.Send(steamId, payload, offset, length, mode);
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

        public bool TryGetRoundTripMilliseconds(PeerId peer, out int milliseconds)
        {
            milliseconds = 0;

            if (_disposed || !_steamIdByPeer.TryGetValue(peer, out ulong steamId))
            {
                return false;
            }

            return _endpoint.TryGetPing(steamId, out milliseconds);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _endpoint.PeerConnected -= OnPeerConnected;
            _endpoint.PeerDisconnected -= OnPeerDisconnected;
            _endpoint.MessageReceived -= OnMessageReceived;
            _endpoint.Dispose();
        }

        private void OnPeerConnected(ulong steamId)
        {
            if (_peerBySteamId.ContainsKey(steamId))
            {
                return;
            }

            PeerId peer = new PeerId(_nextPeerId++);
            _peerBySteamId.Add(steamId, peer);
            _steamIdByPeer.Add(peer, steamId);
            PeerConnected?.Invoke(peer);
        }

        private void OnPeerDisconnected(ulong steamId)
        {
            if (!_peerBySteamId.TryGetValue(steamId, out PeerId peer))
            {
                return;
            }

            _peerBySteamId.Remove(steamId);
            _steamIdByPeer.Remove(peer);
            PeerDisconnected?.Invoke(peer);
        }

        private void OnMessageReceived(ulong steamId, byte[] payload)
        {
            if (!_peerBySteamId.TryGetValue(steamId, out PeerId peer))
            {
                return;
            }

            _inbox.Enqueue(new ReceivedPacket(peer, payload));
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(SteamSdrTransport));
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
