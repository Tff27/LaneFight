using System;

namespace LaneFight.Core.Snapshots
{
    public static class SnapshotHash
    {
        private const ulong OffsetBasis = 14695981039346656037UL;
        private const ulong Prime = 1099511628211UL;

        public static ulong Compute(byte[] buffer, int length)
        {
            if (buffer == null)
            {
                throw new ArgumentNullException(nameof(buffer));
            }

            if (length < 0 || length > buffer.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(length));
            }

            ulong hash = OffsetBasis;
            for (int i = 0; i < length; i++)
            {
                hash ^= buffer[i];
                hash *= Prime;
            }

            return hash;
        }
    }
}
