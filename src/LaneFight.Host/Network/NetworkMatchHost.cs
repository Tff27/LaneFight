using System;
using System.Collections.Generic;
using LaneFight.Core.Math;
using LaneFight.Core.Simulation;
using LaneFight.Core.Snapshots;
using LaneFight.Net;
using LaneFight.Net.Messages;
using LaneFight.Net.Transport;

namespace LaneFight.Host.Network
{
    /// <summary>
    /// Authoritative network loop for one match. Connected clients send input,
    /// the host advances the simulation at a fixed tick and broadcasts a snapshot
    /// to every assigned player. The host never trusts client tick numbers,
    /// player ids, or movement values.
    /// <para>
    /// A host can also be a listen server: it reserves one hero slot for itself and
    /// feeds it through <see cref="SubmitLocalInput(Vec2, InputButtons)"/>. Dedicated
    /// servers leave <see cref="LocalPlayerId"/> unassigned and only simulate peers.
    /// </para>
    /// </summary>
    public sealed class NetworkMatchHost : IDisposable
    {
        private const int MaxPacketsPerTick = 256;

        private readonly ITransport _transport;
        private readonly MatchHost _match;
        private readonly Dictionary<PeerId, int> _playerByPeer = new Dictionary<PeerId, int>();
        private readonly List<PeerId> _peerOrder = new List<PeerId>();
        private readonly HashSet<PeerId> _pendingPeers = new HashSet<PeerId>();
        private readonly Queue<Welcome> _pendingWelcomes = new Queue<Welcome>();
        private readonly PlayerInput[] _inputs;
        private readonly bool[] _hasInput;
        private readonly bool[] _slotInUse;
        private readonly byte[] _welcomeBuffer = new byte[MessageCodec.WelcomeSize];
        private readonly byte[] _snapshotBuffer;
        private readonly int _maxPlayers;
        private bool _disposed;

        /// <summary>
        /// Dedicated-server host: every hero slot is offered to connecting peers.
        /// </summary>
        public NetworkMatchHost(ITransport transport, MatchConfig config, uint seed)
            : this(transport, config, seed, MessageCodec.UnassignedPlayerId)
        {
        }

        /// <summary>
        /// Listen-server host. <paramref name="localPlayerId"/> is the hero slot the
        /// host plays itself; connecting peers take the remaining slots. Pass
        /// <see cref="MessageCodec.UnassignedPlayerId"/> for a dedicated server.
        /// </summary>
        public NetworkMatchHost(ITransport transport, MatchConfig config, uint seed, int localPlayerId)
        {
            _transport = transport ?? throw new ArgumentNullException(nameof(transport));
            _match = new MatchHost(config, seed);
            Seed = seed;
            _maxPlayers = _match.Match.Heroes.Count;
            _inputs = new PlayerInput[_maxPlayers];
            _hasInput = new bool[_maxPlayers];
            _slotInUse = new bool[_maxPlayers];
            _snapshotBuffer = new byte[MessageCodec.MaxSnapshotSize(_maxPlayers)];

            if (localPlayerId != MessageCodec.UnassignedPlayerId
                && (localPlayerId < 0 || localPlayerId >= _maxPlayers))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(localPlayerId),
                    localPlayerId,
                    "The local player id must be a hero slot in [0, "
                    + (_maxPlayers - 1) + "] or " + MessageCodec.UnassignedPlayerId + ".");
            }

            LocalPlayerId = localPlayerId;
            if (HasLocalPlayer)
            {
                _slotInUse[LocalPlayerId] = true;
            }

            _transport.PeerConnected += OnPeerConnected;
            _transport.PeerDisconnected += OnPeerDisconnected;
        }

        public Match Match => _match.Match;

        /// <summary>
        /// Hero slot the host plays, or <see cref="MessageCodec.UnassignedPlayerId"/>
        /// when this host is a dedicated server.
        /// </summary>
        public int LocalPlayerId { get; }

        public bool HasLocalPlayer => LocalPlayerId >= 0;

        /// <summary>Players in the match, including a listen host's local player.</summary>
        public int ConnectedPlayers => _playerByPeer.Count + (HasLocalPlayer ? 1 : 0);

        /// <summary>
        /// Peers that have completed the handshake and own a player slot, in
        /// assignment order. Used by diagnostics such as the console RTT display.
        /// </summary>
        public IReadOnlyList<PeerId> Peers => _peerOrder;

        public bool TryGetRoundTripMilliseconds(PeerId peer, out int milliseconds)
        {
            if (_transport is IPeerMetrics metrics)
            {
                return metrics.TryGetRoundTripMilliseconds(peer, out milliseconds);
            }

            milliseconds = 0;
            return false;
        }

        public uint Seed { get; }

        /// <summary>
        /// Sets the host's own intent for the next <see cref="Tick"/> call. Only valid
        /// on a listen server; a dedicated host has no local hero to drive. The
        /// simulation still clamps the move, exactly as it does for remote input.
        /// </summary>
        public void SubmitLocalInput(Vec2 move, InputButtons buttons)
        {
            ThrowIfDisposed();

            if (!HasLocalPlayer)
            {
                throw new InvalidOperationException(
                    "This host has no local player. Construct it with a local player id to play on it.");
            }

            _inputs[LocalPlayerId] = new PlayerInput(LocalPlayerId, move, buttons);
            _hasInput[LocalPlayerId] = true;
        }

        /// <summary>
        /// Polls the transport, applies queued input, advances one fixed tick and
        /// broadcasts the resulting snapshot. Call this at <see cref="Match.TickRate"/>.
        /// </summary>
        public void Tick()
        {
            ThrowIfDisposed();

            _transport.Poll();
            DrainPackets();
            FlushWelcomes();

            _match.Advance(BuildInputs());
            BroadcastSnapshot();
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

        private void OnPeerConnected(PeerId peer)
        {
            _pendingPeers.Add(peer);
        }

        private void OnPeerDisconnected(PeerId peer)
        {
            _pendingPeers.Remove(peer);

            if (_playerByPeer.Remove(peer, out int playerId))
            {
                _slotInUse[playerId] = false;
                _peerOrder.Remove(peer);
            }
        }

        private void DrainPackets()
        {
            for (int i = 0; i < MaxPacketsPerTick; i++)
            {
                if (!_transport.TryReceive(out PeerId peer, out byte[] payload, out int length))
                {
                    return;
                }

                MessageType type = MessageCodec.ReadType(payload, 0, length);
                switch (type)
                {
                    case MessageType.Hello:
                        AcceptHello(peer, payload, length);
                        break;
                    case MessageType.Input:
                        AcceptInput(peer, payload, length);
                        break;
                }
            }
        }

        private void AcceptHello(PeerId peer, byte[] payload, int length)
        {
            if (!_pendingPeers.Contains(peer))
            {
                return;
            }

            if (!MessageCodec.TryReadHello(payload, 0, length, out HelloMessage hello))
            {
                return;
            }

            _pendingPeers.Remove(peer);

            if (hello.ProtocolVersion != Protocol.Version || _playerByPeer.ContainsKey(peer))
            {
                return;
            }

            int playerId = AllocatePlayerId();
            if (playerId != MessageCodec.UnassignedPlayerId)
            {
                _playerByPeer.Add(peer, playerId);
                _peerOrder.Add(peer);
            }

            _pendingWelcomes.Enqueue(new Welcome(peer, new WelcomeMessage(
                playerId,
                Match.TickRate,
                Seed,
                _maxPlayers,
                Match.Tick)));
        }

        /// <summary>
        /// Lowest free hero slot, skipping the listen host's own slot. A slot freed by
        /// a disconnect is reused by the next peer, so hero ids stay dense.
        /// </summary>
        private int AllocatePlayerId()
        {
            for (int id = 0; id < _maxPlayers; id++)
            {
                if (_slotInUse[id])
                {
                    continue;
                }

                _slotInUse[id] = true;
                return id;
            }

            return MessageCodec.UnassignedPlayerId;
        }

        private void AcceptInput(PeerId peer, byte[] payload, int length)
        {
            if (!_playerByPeer.TryGetValue(peer, out int playerId))
            {
                return;
            }

            if (!MessageCodec.TryReadInput(payload, 0, length, out InputMessage input))
            {
                return;
            }

            if (input.PlayerId != playerId)
            {
                return;
            }

            _inputs[playerId] = new PlayerInput(playerId, input.Move, input.Buttons);
            _hasInput[playerId] = true;
        }

        private PlayerInput[] BuildInputs()
        {
            List<PlayerInput> inputs = new List<PlayerInput>(_maxPlayers);
            for (int i = 0; i < _maxPlayers; i++)
            {
                if (_hasInput[i])
                {
                    inputs.Add(_inputs[i]);
                }
            }

            Array.Clear(_hasInput, 0, _hasInput.Length);
            return inputs.ToArray();
        }

        private void FlushWelcomes()
        {
            while (_pendingWelcomes.Count > 0)
            {
                Welcome welcome = _pendingWelcomes.Dequeue();
                int length = MessageCodec.WriteWelcome(_welcomeBuffer, welcome.Message);
                _transport.Send(welcome.Peer, _welcomeBuffer, 0, length, DeliveryMode.Reliable);
            }
        }

        private void BroadcastSnapshot()
        {
            MatchSnapshot snapshot = _match.Match.CreateSnapshot();
            int length = MessageCodec.WriteSnapshot(_snapshotBuffer, snapshot);

            for (int i = 0; i < _peerOrder.Count; i++)
            {
                PeerId peer = _peerOrder[i];
                if (_playerByPeer.ContainsKey(peer))
                {
                    _transport.Send(peer, _snapshotBuffer, 0, length, DeliveryMode.Unreliable);
                }
            }
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(NetworkMatchHost));
            }
        }

        private readonly struct Welcome
        {
            public Welcome(PeerId peer, WelcomeMessage message)
            {
                Peer = peer;
                Message = message;
            }

            public PeerId Peer { get; }

            public WelcomeMessage Message { get; }
        }
    }
}
