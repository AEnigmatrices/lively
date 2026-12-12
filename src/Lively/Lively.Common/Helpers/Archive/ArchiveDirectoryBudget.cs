using ICSharpCode.SharpZipLib.Zip;
using System;
using System.IO;
using System.Threading;

namespace Lively.Common.Helpers.Archive
{
    // Bound SharpZipLib's central-directory allocation before it constructs
    // ZipEntry objects. Accept only single-disk, non-embedded classic end
    // records; ZIP64 end records are outside the initial size policy.
    internal static class ArchiveDirectoryBudget
    {
        private const int EndSize = 22;
        private const int CentralHeaderSize = 46;
        private const int MaxCentralBytes = 16 * 1024 * 1024;
        private const uint EndSignature = 0x06054b50;
        private const uint Zip64LocatorSignature = 0x07064b50;
        private const uint CentralSignature = 0x02014b50;

        internal static ZipFile Open(Stream input, ArchiveExtractionLimits limits, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            if (!input.CanSeek || input.Length < EndSize || input.Length > limits.MaxArchiveBytes)
                throw new InvalidDataException("Archive input exceeds policy or has no end record.");

            // Same backwards search bounds as the pinned ZIP reader. Require
            // the selected record to account for the entire trailing comment.
            int tailLength = (int)Math.Min(input.Length, EndSize + ushort.MaxValue + 20);
            var tail = new byte[tailLength];
            input.Position = input.Length - tailLength;
            int filled = 0;
            while (filled < tail.Length)
            {
                cancellation.ThrowIfCancellationRequested();
                int count = input.Read(tail, filled, tail.Length - filled);
                if (count == 0)
                    throw new InvalidDataException("Truncated archive end record.");
                filled += count;
            }
            int end = tail.Length - EndSize;
            int minimum = Math.Max(0, end - ushort.MaxValue);
            while (end >= minimum && Read32(tail, end) != EndSignature)
                end--;
            if (end < minimum || end + EndSize + Read16(tail, end + 20) != tail.Length)
                throw new InvalidDataException("Invalid archive end record.");
            if (end >= 20 && Read32(tail, end - 20) == Zip64LocatorSignature)
                throw new InvalidDataException("ZIP64 central directories are not supported by the initial archive policy.");

            int entries = Read16(tail, end + 10);
            long size = Read32(tail, end + 12);
            long offset = Read32(tail, end + 16);
            long endOffset = input.Length - tail.Length + end;
            if (Read16(tail, end + 4) != 0 || Read16(tail, end + 6) != 0 ||
                Read16(tail, end + 8) != entries || entries > limits.MaxEntries ||
                size > MaxCentralBytes || size < (long)entries * CentralHeaderSize ||
                offset + size != endOffset)
                throw new InvalidDataException("Archive central directory exceeds policy or is not self-contained.");

            // Validate record boundaries and variable-length fields before
            // handing the same open input to the library. No directory payloads
            // or local file data are read by this structural check.
            using (var reader = new BinaryReader(input, System.Text.Encoding.UTF8, true))
            {
                input.Position = offset;
                for (int i = 0; i < entries; i++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    long start = input.Position;
                    if (endOffset - start < CentralHeaderSize || reader.ReadUInt32() != CentralSignature)
                        throw new InvalidDataException("Invalid archive directory header.");
                    input.Position = start + 28;
                    int name = reader.ReadUInt16();
                    int extra = reader.ReadUInt16();
                    int comment = reader.ReadUInt16();
                    int disk = reader.ReadUInt16();
                    long next = start + CentralHeaderSize + name + extra + comment;
                    if (name == 0 || name > 4096 || disk != 0 || next > endOffset)
                        throw new InvalidDataException("Archive directory entry exceeds policy.");
                    input.Position = next;
                }
                if (input.Position != endOffset)
                    throw new InvalidDataException("Archive central directory length mismatch.");
            }

            cancellation.ThrowIfCancellationRequested();
            input.Position = 0;
            var archive = new ZipFile(input);
            if (archive.Count != entries)
            {
                ((IDisposable)archive).Dispose();
                throw new InvalidDataException("Archive entry count mismatch.");
            }
            return archive;
        }

        private static int Read16(byte[] bytes, int index) =>
            bytes[index] | (bytes[index + 1] << 8);

        private static uint Read32(byte[] bytes, int index) =>
            (uint)bytes[index] | ((uint)bytes[index + 1] << 8) |
            ((uint)bytes[index + 2] << 16) | ((uint)bytes[index + 3] << 24);
    }
}
