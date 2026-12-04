using System;

namespace LaneFight.Net.Transport
{
    public readonly struct PeerId : IEquatable<PeerId>
    {
        public PeerId(int value)
        {
            Value = value;
        }

        public int Value { get; }

        public bool Equals(PeerId other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is PeerId other && Equals(other);

        public override int GetHashCode() => Value;

        public override string ToString() => Value.ToString();
    }
}
