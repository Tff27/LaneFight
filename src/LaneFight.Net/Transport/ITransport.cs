using System;

namespace LaneFight.Net.Transport
{
    /// <summary>
    /// Transport-agnostic boundary. Steam SDR, LiteNetLib, and loopback
    /// implementations all present this surface to the host.
    /// </summary>
    public interface ITransport
    {
        event Action<PeerId>? PeerConnected;

        event Action<PeerId>? PeerDisconnected;

        void Poll();

        void Send(PeerId peer, byte[] payload, int offset, int length, DeliveryMode mode);

        bool TryReceive(out PeerId peer, out byte[] payload, out int length);
    }
}
