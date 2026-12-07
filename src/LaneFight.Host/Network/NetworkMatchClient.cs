using System;
using LaneFight.Core.Math;
using LaneFight.Core.Simulation;
using LaneFight.Core.Snapshots;
using LaneFight.Net.Messages;
using LaneFight.Net.Transport;

namespace LaneFight.Host.Network
{
    /// <summary>
    /// Client half of a networked match. It announces the protocol version on
    /// connect, stores the newest snapshot the host broadcasts and forwards
    /// local intent. Prediction and interpolation arrive in M3; M1 only proves
    /// that real inputs reach the host and real snapshots come back.
    /// </summary>
    public sealed class NetworkMatchClient : IDisposable
    {
        private readonly ITransport _transport;
        private readonly byte[] _helloBuffer = new byte[MessageCodec.HelloSize];
        private readonly byte[] _inputBuffer = new byte[MessageCodec.InputSize];

        private PeerId _serverPeer;
        private bool _hasServerPeer;
        private bool _disposed;

        public NetworkMatchClient(ITransport transport)
        {
            _transport = transport ?? throw new ArgumentNullException(nameof(transport));
            _transport.PeerConnected += OnPeerConnected;
            _transport.PeerDisconnected += OnPeerDisconnected;
        }

        public event Action<MatchSnapshot>? SnapshotReceived;

        public int PlayerId { get; private set; } = MessageCodec.UnassignedPlayerId;

        public int Tick { get; private set; } = -1;

        public int TickRate { get; private set; }

        public int HeroCount { get; private set; }

        public uint Seed { get; private set; }

        public MatchSnapshot? LatestSnapshot { get; private set; }

        public int SnapshotsReceived { get; private set; }

        public bool IsConnected => _hasServerPeer;

        public bool IsAssigned => PlayerId != MessageCodec.UnassignedPlayerId;

        public bool TryGetServerPeer(out PeerId peer)
        {
            peer = _serverPeer;
            return _hasServerPeer;
        }

        public void Poll()
        {
            ThrowIfDisposed();
            _transport.Poll();

            while (_transport.TryReceive(out _, out byte[] payload, out int length))
            {
                switch (MessageCodec.ReadType(payload, 0, length))
                {
                    case MessageType.Welcome:
                        AcceptWelcome(payload, length);
                        break;
                    case MessageType.Snapshot:
                        AcceptSnapshot(payload, length);
                        break;
                }
            }
        }

        /// <summary>
        /// Sends this client's intent for the next tick. Does nothing until the
        /// host has assigned a player slot.
        /// </summary>
        /// <returns>
        /// The tick the input applies to, or -1 when nothing was sent because the
        /// client is not connected or not assigned yet.
        /// </returns>
        public int SendInput(Vec2 move, InputButtons buttons)
        {
            ThrowIfDisposed();

            if (!_hasServerPeer || !IsAssigned)
            {
                return -1;
            }

            int tick = Tick + 1;
            if (tick < 0)
            {
                tick = 0;
            }

            int length = MessageCodec.WriteInput(
                _inputBuffer,
                new InputMessage(PlayerId, tick, move, buttons));
            _transport.Send(_serverPeer, _inputBuffer, 0, length, DeliveryMode.Unreliable);
            return tick;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _transport.PeerConnected -= OnPeerConnected;
            _transport.PeerDisconnected -= OnPeerDisconnected;
        }

        private void AcceptWelcome(byte[] payload, int length)
        {
            if (!MessageCodec.TryReadWelcome(payload, 0, length, out WelcomeMessage welcome))
            {
                return;
            }

            PlayerId = welcome.PlayerId;
            TickRate = welcome.TickRate;
            Seed = welcome.Seed;
            HeroCount = welcome.HeroCount;
            Tick = welcome.Tick;
        }

        private void AcceptSnapshot(byte[] payload, int length)
        {
            if (!MessageCodec.TryReadSnapshot(payload, 0, length, out MatchSnapshot? snapshot) || snapshot == null)
            {
                return;
            }

            LatestSnapshot = snapshot;
            Tick = snapshot.Tick;
            SnapshotsReceived++;
            SnapshotReceived?.Invoke(snapshot);
        }

        private void OnPeerConnected(PeerId peer)
        {
            _serverPeer = peer;
            _hasServerPeer = true;

            int length = MessageCodec.WriteHello(_helloBuffer);
            _transport.Send(peer, _helloBuffer, 0, length, DeliveryMode.Reliable);
        }

        private void OnPeerDisconnected(PeerId peer)
        {
            if (!_hasServerPeer || !peer.Equals(_serverPeer))
            {
                return;
            }

            _hasServerPeer = false;
            PlayerId = MessageCodec.UnassignedPlayerId;
            LatestSnapshot = null;
            Tick = -1;
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(NetworkMatchClient));
            }
        }
    }
}
