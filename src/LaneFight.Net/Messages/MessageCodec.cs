using System;
using System.IO;
using LaneFight.Core.Math;
using LaneFight.Core.Simulation;
using LaneFight.Core.Snapshots;

namespace LaneFight.Net.Messages
{
    /// <summary>
    /// Hand-rolled little-endian codec for the M1 control and game messages.
    /// Decoders never throw on malformed remote data; they return false so a bad
    /// packet can be dropped without taking the session down.
    /// </summary>
    public static class MessageCodec
    {
        public const int UnassignedPlayerId = -1;

        public const int HelloSize = 1 + 4;

        public const int WelcomeSize = 1 + 4 + 4 + 4 + 4 + 4;

        public const int InputSize = 1 + 4 + 4 + 4 + 4 + 1;

        public static int MaxSnapshotSize(int heroCount) => 1 + SnapshotWriter.MaxSizeFor(heroCount);

        public static int WriteHello(byte[] buffer)
        {
            if (buffer == null)
            {
                throw new ArgumentNullException(nameof(buffer));
            }

            WireWriter writer = new WireWriter(buffer);
            writer.WriteByte((byte)MessageType.Hello);
            writer.WriteInt32(Protocol.Version);
            return writer.Position;
        }

        public static bool TryReadHello(byte[]? buffer, int offset, int length, out HelloMessage message)
        {
            message = default;
            if (!HasType(buffer, offset, length, MessageType.Hello, HelloSize))
            {
                return false;
            }

            WireReader reader = new WireReader(buffer!, offset, length);
            reader.ReadByte();
            message = new HelloMessage(reader.ReadInt32());
            return true;
        }

        public static int WriteWelcome(byte[] buffer, WelcomeMessage message)
        {
            if (buffer == null)
            {
                throw new ArgumentNullException(nameof(buffer));
            }

            WireWriter writer = new WireWriter(buffer);
            writer.WriteByte((byte)MessageType.Welcome);
            writer.WriteInt32(message.PlayerId);
            writer.WriteInt32(message.TickRate);
            writer.WriteInt32(unchecked((int)message.Seed));
            writer.WriteInt32(message.HeroCount);
            writer.WriteInt32(message.Tick);
            return writer.Position;
        }

        public static bool TryReadWelcome(byte[]? buffer, int offset, int length, out WelcomeMessage message)
        {
            message = default;
            if (!HasType(buffer, offset, length, MessageType.Welcome, WelcomeSize))
            {
                return false;
            }

            WireReader reader = new WireReader(buffer!, offset, length);
            reader.ReadByte();
            message = new WelcomeMessage(
                reader.ReadInt32(),
                reader.ReadInt32(),
                unchecked((uint)reader.ReadInt32()),
                reader.ReadInt32(),
                reader.ReadInt32());
            return true;
        }

        public static int WriteInput(byte[] buffer, InputMessage message)
        {
            if (buffer == null)
            {
                throw new ArgumentNullException(nameof(buffer));
            }

            WireWriter writer = new WireWriter(buffer);
            writer.WriteByte((byte)MessageType.Input);
            writer.WriteInt32(message.PlayerId);
            writer.WriteInt32(message.Tick);
            writer.WriteFloat(message.Move.X);
            writer.WriteFloat(message.Move.Y);
            writer.WriteByte((byte)message.Buttons);
            return writer.Position;
        }

        public static bool TryReadInput(byte[]? buffer, int offset, int length, out InputMessage message)
        {
            message = default;
            if (!HasType(buffer, offset, length, MessageType.Input, InputSize))
            {
                return false;
            }

            WireReader reader = new WireReader(buffer!, offset, length);
            reader.ReadByte();
            message = new InputMessage(
                reader.ReadInt32(),
                reader.ReadInt32(),
                new Vec2(reader.ReadFloat(), reader.ReadFloat()),
                (InputButtons)reader.ReadByte());
            return true;
        }

        public static int WriteSnapshot(byte[] buffer, MatchSnapshot snapshot)
        {
            if (buffer == null)
            {
                throw new ArgumentNullException(nameof(buffer));
            }

            if (snapshot == null)
            {
                throw new ArgumentNullException(nameof(snapshot));
            }

            if (buffer.Length < MaxSnapshotSize(snapshot.Heroes.Length))
            {
                throw new ArgumentException(
                    "Buffer must have at least " + MaxSnapshotSize(snapshot.Heroes.Length) + " bytes.",
                    nameof(buffer));
            }

            buffer[0] = (byte)MessageType.Snapshot;
            return 1 + SnapshotWriter.Write(snapshot, buffer, 1);
        }

        public static bool TryReadSnapshot(byte[]? buffer, int offset, int length, out MatchSnapshot? snapshot)
        {
            snapshot = null;
            if (!HasType(buffer, offset, length, MessageType.Snapshot, 1))
            {
                return false;
            }

            try
            {
                snapshot = SnapshotReader.Read(buffer!, offset + 1, length - 1);
                return true;
            }
            catch (InvalidDataException)
            {
                return false;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        public static MessageType ReadType(byte[]? buffer, int offset, int length)
        {
            if (buffer == null || offset < 0 || offset >= buffer.Length || length < 1 || length > buffer.Length - offset)
            {
                return MessageType.Unknown;
            }

            switch (buffer[offset])
            {
                case (byte)MessageType.Hello:
                    return MessageType.Hello;
                case (byte)MessageType.Welcome:
                    return MessageType.Welcome;
                case (byte)MessageType.Input:
                    return MessageType.Input;
                case (byte)MessageType.Snapshot:
                    return MessageType.Snapshot;
                default:
                    return MessageType.Unknown;
            }
        }

        private static bool HasType(byte[]? buffer, int offset, int length, MessageType expected, int minimumSize)
        {
            if (buffer == null || offset < 0 || offset > buffer.Length)
            {
                return false;
            }

            if (length < minimumSize || length > buffer.Length - offset)
            {
                return false;
            }

            return buffer[offset] == (byte)expected;
        }
    }
}
