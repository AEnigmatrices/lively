using System;

namespace Lively.Common.Helpers.Archive
{
    /// <summary>Finite resource ceilings per archive, not per application session.</summary>
    public sealed class ArchiveExtractionLimits
    {
        public static ArchiveExtractionLimits Default { get; } = new ArchiveExtractionLimits(
            2L * 1024 * 1024 * 1024, 2L * 1024 * 1024 * 1024, 4L * 1024 * 1024 * 1024, 10000);
        public long MaxArchiveBytes { get; }
        public long MaxEntryBytes { get; }
        public long MaxTotalBytes { get; }
        public int MaxEntries { get; }

        public ArchiveExtractionLimits(long maxArchiveBytes, long maxEntryBytes, long maxTotalBytes, int maxEntries)
        {
            if (maxArchiveBytes <= 0 || maxArchiveBytes > 2L * 1024 * 1024 * 1024 ||
                maxEntryBytes <= 0 || maxEntryBytes > 2L * 1024 * 1024 * 1024 ||
                maxTotalBytes <= 0 || maxTotalBytes > 4L * 1024 * 1024 * 1024 ||
                maxEntries <= 0 || maxEntries > 10000)
                throw new ArgumentOutOfRangeException(nameof(maxArchiveBytes), "Archive limits must be positive and within policy ceilings.");
            MaxArchiveBytes = maxArchiveBytes;
            MaxEntryBytes = maxEntryBytes;
            MaxTotalBytes = maxTotalBytes;
            MaxEntries = maxEntries;
        }
    }
}
