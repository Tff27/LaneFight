using System;

namespace LaneFight.Core.Math
{
    public readonly struct Vec2 : IEquatable<Vec2>
    {
        public Vec2(float x, float y)
        {
            X = x;
            Y = y;
        }

        public float X { get; }

        public float Y { get; }

        public static Vec2 Zero => new Vec2(0f, 0f);

        public float LengthSquared => (X * X) + (Y * Y);

        public float Length => MathF.Sqrt(LengthSquared);

        public static Vec2 operator +(Vec2 left, Vec2 right) => new Vec2(left.X + right.X, left.Y + right.Y);

        public static Vec2 operator -(Vec2 left, Vec2 right) => new Vec2(left.X - right.X, left.Y - right.Y);

        public static Vec2 operator *(Vec2 value, float scalar) => new Vec2(value.X * scalar, value.Y * scalar);

        public Vec2 ClampedToLength(float maxLength)
        {
            float lengthSquared = LengthSquared;
            float maxLengthSquared = maxLength * maxLength;

            if (lengthSquared <= maxLengthSquared || lengthSquared <= 0f)
            {
                return this;
            }

            float scale = maxLength / MathF.Sqrt(lengthSquared);
            return new Vec2(X * scale, Y * scale);
        }

        public bool Equals(Vec2 other) => X.Equals(other.X) && Y.Equals(other.Y);

        public override bool Equals(object? obj) => obj is Vec2 other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return (X.GetHashCode() * 397) ^ Y.GetHashCode();
            }
        }

        public override string ToString() => "(" + X + ", " + Y + ")";
    }
}
