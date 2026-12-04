using System;
using System.Runtime.InteropServices;

namespace LaneFight.Net.Messages
{
    internal struct WireWriter
    {
        private readonly byte[] _buffer;

        public WireWriter(byte[] buffer)
        {
            _buffer = buffer ?? throw new ArgumentNullException(nameof(buffer));
            Position = 0;
        }

        public int Position { get; private set; }

        public void WriteByte(byte value)
        {
            Ensure(1);
            _buffer[Position++] = value;
        }

        public void WriteInt32(int value)
        {
            Ensure(4);
            uint bits = unchecked((uint)value);
            _buffer[Position++] = (byte)bits;
            _buffer[Position++] = (byte)(bits >> 8);
            _buffer[Position++] = (byte)(bits >> 16);
            _buffer[Position++] = (byte)(bits >> 24);
        }

        public void WriteFloat(float value) => WriteInt32(FloatBits.ToInt32(value));

        private void Ensure(int count)
        {
            if (Position + count > _buffer.Length)
            {
                throw new InvalidOperationException("Wire buffer is too small.");
            }
        }
    }

    internal struct WireReader
    {
        private readonly byte[] _buffer;
        private readonly int _end;

        public WireReader(byte[] buffer, int offset, int length)
        {
            if (buffer == null)
            {
                throw new ArgumentNullException(nameof(buffer));
            }

            if (offset < 0 || offset > buffer.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(offset));
            }

            if (length < 0 || length > buffer.Length - offset)
            {
                throw new ArgumentOutOfRangeException(nameof(length));
            }

            _buffer = buffer;
            _end = offset + length;
            Position = offset;
        }

        public int Position { get; private set; }

        public byte ReadByte()
        {
            Ensure(1);
            return _buffer[Position++];
        }

        public int ReadInt32()
        {
            Ensure(4);
            int value = unchecked((int)((uint)_buffer[Position]
                | ((uint)_buffer[Position + 1] << 8)
                | ((uint)_buffer[Position + 2] << 16)
                | ((uint)_buffer[Position + 3] << 24)));
            Position += 4;
            return value;
        }

        public float ReadFloat() => FloatBits.ToSingle(ReadInt32());

        private void Ensure(int count)
        {
            if (Position + count > _end)
            {
                throw new ArgumentException("Wire message is truncated.");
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
