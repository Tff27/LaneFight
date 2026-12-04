using System;
using System.Runtime.InteropServices;

namespace LaneFight.Core.Snapshots
{
    public static class SnapshotWriter
    {
        public const uint Magic = 0x4E53464Cu;

        public const ushort Version = 1;

        private const int HeaderSize = 16;
        private const int HeroSize = 37;

        public static int MaxSizeFor(int heroCount)
        {
            if (heroCount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(heroCount));
            }

            return HeaderSize + (HeroSize * heroCount);
        }

        public static int Write(MatchSnapshot snapshot, byte[] buffer) => Write(snapshot, buffer, 0);

        public static int Write(MatchSnapshot snapshot, byte[] buffer, int offset)
        {
            if (snapshot == null)
            {
                throw new ArgumentNullException(nameof(snapshot));
            }

            if (buffer == null)
            {
                throw new ArgumentNullException(nameof(buffer));
            }

            if (offset < 0 || offset > buffer.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(offset));
            }

            int required = MaxSizeFor(snapshot.Heroes.Length);
            if (buffer.Length - offset < required)
            {
                throw new ArgumentException("Buffer must have at least " + required + " bytes available.", nameof(buffer));
            }

            ByteWriter writer = new ByteWriter(buffer, offset);
            writer.WriteUInt32(Magic);
            writer.WriteUInt16(Version);
            writer.WriteInt32(snapshot.Tick);
            writer.WriteUInt32(snapshot.RngState);
            writer.WriteUInt16(checked((ushort)snapshot.Heroes.Length));

            for (int i = 0; i < snapshot.Heroes.Length; i++)
            {
                HeroSnapshot hero = snapshot.Heroes[i];
                writer.WriteInt32(hero.Id);
                writer.WriteByte(checked((byte)hero.Team));
                writer.WriteFloat(hero.Position.X);
                writer.WriteFloat(hero.Position.Y);
                writer.WriteFloat(hero.Velocity.X);
                writer.WriteFloat(hero.Velocity.Y);
                writer.WriteFloat(hero.Health);
                writer.WriteFloat(hero.AttackCooldownRemaining);
                writer.WriteInt32(hero.Kills);
                writer.WriteInt32(hero.Deaths);
            }

            return writer.Position - offset;
        }
    }

    internal struct ByteWriter
    {
        private readonly byte[] _buffer;

        public ByteWriter(byte[] buffer, int offset)
        {
            _buffer = buffer ?? throw new ArgumentNullException(nameof(buffer));
            if (offset < 0 || offset > buffer.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(offset));
            }

            Position = offset;
        }

        public int Position { get; private set; }

        public void WriteByte(byte value)
        {
            Ensure(1);
            _buffer[Position++] = value;
        }

        public void WriteUInt16(ushort value)
        {
            Ensure(2);
            _buffer[Position++] = (byte)value;
            _buffer[Position++] = (byte)(value >> 8);
        }

        public void WriteUInt32(uint value)
        {
            Ensure(4);
            _buffer[Position++] = (byte)value;
            _buffer[Position++] = (byte)(value >> 8);
            _buffer[Position++] = (byte)(value >> 16);
            _buffer[Position++] = (byte)(value >> 24);
        }

        public void WriteInt32(int value) => WriteUInt32(unchecked((uint)value));

        public void WriteFloat(float value) => WriteInt32(FloatBits.ToInt32(value));

        private void Ensure(int count)
        {
            if (Position + count > _buffer.Length)
            {
                throw new InvalidOperationException("Snapshot buffer is too small.");
            }
        }
    }

    [StructLayout(LayoutKind.Explicit)]
    internal struct FloatBits
    {
        [FieldOffset(0)]
        private float _asFloat;

        [FieldOffset(0)]
        private int _asInt;

        public static int ToInt32(float value)
        {
            FloatBits bits = default;
            bits._asFloat = value;
            return bits._asInt;
        }

        public static float ToSingle(int value)
        {
            FloatBits bits = default;
            bits._asInt = value;
            return bits._asFloat;
        }
    }
}
