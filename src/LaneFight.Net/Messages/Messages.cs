using LaneFight.Core.Math;
using LaneFight.Core.Simulation;

namespace LaneFight.Net.Messages
{
    /// <summary>
    /// First message a client sends. The host only assigns a player slot after
    /// receiving a Hello with a matching protocol version.
    /// </summary>
    public readonly struct HelloMessage
    {
        public HelloMessage(int protocolVersion)
        {
            ProtocolVersion = protocolVersion;
        }

        public int ProtocolVersion { get; }
    }

    /// <summary>
    /// Host's answer to a Hello. A player id of <see cref="MessageCodec.UnassignedPlayerId"/>
    /// means the match is full.
    /// </summary>
    public readonly struct WelcomeMessage
    {
        public WelcomeMessage(int playerId, int tickRate, uint seed, int heroCount, int tick)
        {
            PlayerId = playerId;
            TickRate = tickRate;
            Seed = seed;
            HeroCount = heroCount;
            Tick = tick;
        }

        public int PlayerId { get; }

        public int TickRate { get; }

        public uint Seed { get; }

        public int HeroCount { get; }

        public int Tick { get; }
    }

    /// <summary>
    /// One player's intent for a tick. The player id is echoed from the Welcome
    /// so the host can drop packets that do not belong to the sending peer.
    /// </summary>
    public readonly struct InputMessage
    {
        public InputMessage(int playerId, int tick, Vec2 move, InputButtons buttons)
        {
            PlayerId = playerId;
            Tick = tick;
            Move = move;
            Buttons = buttons;
        }

        public int PlayerId { get; }

        public int Tick { get; }

        public Vec2 Move { get; }

        public InputButtons Buttons { get; }
    }
}
