using System;
using System.IO;
using LaneFight.Core.Math;

namespace LaneFight.Core.Snapshots
{
    public static class SnapshotReader
    {
        public static MatchSnapshot Read(byte[] buffer, int length) => Read(buffer, 0, length);

        public static MatchSnapshot Read(byte[] buffer, int offset, int length)
        {
            if (buffer == null)
            {
                throw new ArgumentNullException(nameof(buffer));
            }

            ByteReader reader = new ByteReader(buffer, offset, length);

            uint magic = reader.ReadUInt32();
            if (magic != SnapshotWriter.Magic)
            {
                throw new InvalidDataException("Snapshot magic is invalid.");
            }

            ushort version = reader.ReadUInt16();
            if (version != SnapshotWriter.Version)
            {
                throw new InvalidDataException("Snapshot version " + version + " is not supported.");
            }

            int tick = reader.ReadInt32();
            uint rngState = reader.ReadUInt32();
            ushort count = reader.ReadUInt16();

            int required = SnapshotWriter.MaxSizeFor(count);
            if (length < required)
            {
                throw new InvalidDataException("Snapshot is truncated.");
            }

            HeroSnapshot[] heroes = new HeroSnapshot[count];
            for (int i = 0; i < count; i++)
            {
                int id = reader.ReadInt32();
                int team = reader.ReadByte();
                Vec2 position = new Vec2(reader.ReadFloat(), reader.ReadFloat());
                Vec2 velocity = new Vec2(reader.ReadFloat(), reader.ReadFloat());
                float health = reader.ReadFloat();
                float cooldown = reader.ReadFloat();
                int kills = reader.ReadInt32();
                int deaths = reader.ReadInt32();

                heroes[i] = new HeroSnapshot(id, team, position, velocity, health, cooldown, kills, deaths);
            }

            return new MatchSnapshot(tick, rngState, heroes);
        }
    }

    internal struct ByteReader
    {
        private readonly byte[] _buffer;
        private readonly int _end;

        public ByteReader(byte[] buffer, int offset, int length)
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

        public ushort ReadUInt16()
        {
            Ensure(2);
            ushort value = (ushort)(_buffer[Position] | (_buffer[Position + 1] << 8));
            Position += 2;
            return value;
        }

        public uint ReadUInt32()
        {
            Ensure(4);
            uint value = (uint)(_buffer[Position]
                | (_buffer[Position + 1] << 8)
                | (_buffer[Position + 2] << 16)
                | (_buffer[Position + 3] << 24));
            Position += 4;
            return value;
        }

        public int ReadInt32() => unchecked((int)ReadUInt32());

        public float ReadFloat() => FloatBits.ToSingle(ReadInt32());

        private void Ensure(int count)
        {
            if (Position + count > _end)
            {
                throw new InvalidDataException("Snapshot is truncated.");
            }
        }
    }
}
