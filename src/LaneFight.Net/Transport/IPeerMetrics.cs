namespace LaneFight.Net.Transport
{
    /// <summary>
    /// Optional transport capability for reporting per-peer round-trip time.
    /// Transports that cannot measure latency simply do not implement it.
    /// </summary>
    public interface IPeerMetrics
    {
        bool TryGetRoundTripMilliseconds(PeerId peer, out int milliseconds);
    }
}
