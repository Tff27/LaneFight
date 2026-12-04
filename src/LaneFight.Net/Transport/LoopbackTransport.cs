using System;
using System.Collections.Generic;

namespace LaneFight.Net.Transport
{
    /// <summary>
    /// In-process transport used by tests and offline tooling. Two endpoints are
    /// created as a pair; messages are copied so callers cannot mutate them after
    /// sending.
    /// </summary>
    public sealed class LoopbackTransport : ITransport
    {
        private readonly Queue<ReceivedPacket> _inbox = new Queue<ReceivedPacket>();

        private LoopbackTransport? _remote;
        private bool _connected;

        private LoopbackTransport(int localPeerId)
        {
            LocalPeerId = new PeerId(localPeerId);
        }

        public event Action<PeerId>? PeerConnected;

        public event Action<PeerId>? PeerDisconnected;

        public PeerId LocalPeerId { get; }

        public static void CreatePair(out LoopbackTransport first, out LoopbackTransport second)
        {
            first = new LoopbackTransport(0);
            second = new LoopbackTransport(1);
            first._remote = second;
            second._remote = first;
        }

        public void Connect()
        {
            if (_remote == null)
            {
                throw new InvalidOperationException("Transport is not paired.");
            }

            if (_connected)
            {
                return;
            }

            _connected = true;
            _remote._connected = true;

            PeerConnected?.Invoke(_remote.LocalPeerId);
            _remote.PeerConnected?.Invoke(LocalPeerId);
        }

        public void Disconnect()
        {
            if (!_connected || _remote == null)
            {
                return;
            }

            _connected = false;
            _remote._connected = false;

            PeerDisconnected?.Invoke(_remote.LocalPeerId);
            _remote.PeerDisconnected?.Invoke(LocalPeerId);
        }

        public void Poll()
        {
        }

        public void Send(PeerId peer, byte[] payload, int offset, int length, DeliveryMode mode)
        {
            if (payload == null)
            {
                throw new ArgumentNullException(nameof(payload));
            }

            if (offset < 0 || length < 0 || offset + length > payload.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(offset));
            }

            if (!_connected || _remote == null)
            {
                throw new InvalidOperationException("Transport is not connected.");
            }

            if (!peer.Equals(_remote.LocalPeerId))
            {
                throw new InvalidOperationException("Unknown peer " + peer + ".");
            }

            byte[] copy = new byte[length];
            Array.Copy(payload, offset, copy, 0, length);
            _remote._inbox.Enqueue(new ReceivedPacket(LocalPeerId, copy));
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
