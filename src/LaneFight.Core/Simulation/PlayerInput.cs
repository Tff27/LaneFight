using System;
using LaneFight.Core.Math;

namespace LaneFight.Core.Simulation
{
    [Flags]
    public enum InputButtons
    {
        None = 0,
        BasicAttack = 1 << 0,
        Ability1 = 1 << 1,
        Ability2 = 1 << 2
    }

    /// <summary>
    /// One player's intent for a single tick. The host clamps and validates this;
    /// clients are never trusted to produce a legal move.
    /// </summary>
    public readonly struct PlayerInput
    {
        public PlayerInput(int playerId, Vec2 move, InputButtons buttons = InputButtons.None)
        {
            PlayerId = playerId;
            Move = move;
            Buttons = buttons;
        }

        public int PlayerId { get; }

        public Vec2 Move { get; }

        public InputButtons Buttons { get; }

        public static PlayerInput Idle(int playerId) => new PlayerInput(playerId, Vec2.Zero);
    }
}
