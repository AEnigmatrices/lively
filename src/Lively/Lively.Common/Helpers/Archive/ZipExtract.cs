using ICSharpCode.SharpZipLib.Checksum;
using ICSharpCode.SharpZipLib.Zip;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace Lively.Common.Helpers.Archive
{
    public static class ZipExtract
    {
        private sealed class PlannedEntry
        {
            internal ZipEntry Entry;
            internal string Path;
        }

        /// <summary>
        /// Preflight all entry paths before creating files. Existing files are
        /// never overwritten, including when called by the bundle installer.
        /// Resource ceilings and streaming integrity checks apply to every call.
        /// Caller-owned staging and rollback remain separate requirements.
        /// </summary>
        public static void ZipExtractFile(string archivePath, string outFolder, bool isLivelyFile) =>
            ZipExtractFile(archivePath, outFolder, isLivelyFile, ArchiveExtractionLimits.Default, CancellationToken.None);

        public static void ZipExtractFile(string archivePath, string outFolder, bool isLivelyFile,
            ArchiveExtractionLimits limits, CancellationToken cancellation = default)
        {
            if (limits == null)
                throw new ArgumentNullException(nameof(limits));
            cancellation.ThrowIfCancellationRequested();
            var root = ArchivePathPolicy.GetRoot(outFolder);
            ArchivePathPolicy.CheckDirectoryChain(root);
            using (Stream fsInput = File.OpenRead(archivePath))
            using (var zf = ArchiveDirectoryBudget.Open(fsInput, limits, cancellation))
            {
                var paths = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                var explicitPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var plan = new List<PlannedEntry>();
                bool hasMetadata = false;
                long declaredTotal = 0;
                foreach (ZipEntry entry in zf)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if ((!entry.IsDirectory && !entry.IsFile) || entry.IsCrypted ||
                        (entry.CompressionMethod != CompressionMethod.Stored &&
                         entry.CompressionMethod != CompressionMethod.Deflated))
                        throw new InvalidDataException("Unsupported archive entry type.");
                    ArchivePathPolicy.CheckEntryAttributes(entry.ExternalFileAttributes, entry.IsDirectory);
                    if (entry.Size < 0 || entry.CompressedSize < 0 || entry.Crc < 0 ||
                        entry.CompressedSize > fsInput.Length ||
                        entry.Size > limits.MaxEntryBytes || entry.Size > limits.MaxTotalBytes - declaredTotal ||
                        (entry.IsDirectory && entry.Size != 0))
                        throw new InvalidDataException("Archive entry exceeds declared resource limits.");
                    declaredTotal += entry.Size;
                    if (entry.Name.Length > 1024 || entry.Name.Count(c => c == '/' || c == '\\') > 32)
                        throw new InvalidDataException("Archive entry path exceeds policy depth or length.");
                    var destination = ArchivePathPolicy.Resolve(root, entry.Name, entry.IsDirectory);
                    if (!explicitPaths.Add(destination))
                        throw new InvalidDataException("Duplicate archive entry.");

                    // Include implicit directories in collision detection.
                    var current = destination;
                    bool isDirectory = entry.IsDirectory;
                    while (!string.Equals(current, root, StringComparison.OrdinalIgnoreCase))
                    {
                        if (paths.TryGetValue(current, out var previous) && previous != isDirectory)
                            throw new InvalidDataException("Archive file/directory collision.");
                        paths[current] = isDirectory;
                        if (paths.Count > 50000)
                            throw new InvalidDataException("Archive path count exceeds policy.");
                        current = Path.GetDirectoryName(current);
                        isDirectory = true;
                    }

                    if (entry.IsDirectory)
                        ArchivePathPolicy.CheckDirectoryChain(destination);
                    else
                    {
                        ArchivePathPolicy.CheckDirectoryChain(Path.GetDirectoryName(destination));
                        ArchivePathPolicy.RequireMissing(destination);
                        hasMetadata |= string.Equals(destination, Path.Combine(root, "LivelyInfo.json"),
                            StringComparison.OrdinalIgnoreCase);
                    }
                    plan.Add(new PlannedEntry { Entry = entry, Path = destination });
                }

                if (isLivelyFile && !hasMetadata)
                    throw new InvalidDataException("LivelyInfo.json not found at archive root.");

                cancellation.ThrowIfCancellationRequested();
                ArchivePathPolicy.CreateDirectory(root);
                var buffer = new byte[81920];
                long writtenTotal = 0;
                foreach (var item in plan)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (item.Entry.IsDirectory)
                    {
                        ArchivePathPolicy.CreateDirectory(item.Path);
                        continue;
                    }

                    ArchivePathPolicy.CreateDirectory(Path.GetDirectoryName(item.Path));
                    ArchivePathPolicy.RequireMissing(item.Path);
                    using (var zipStream = zf.GetInputStream(item.Entry))
                    using (Stream output = new FileStream(item.Path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        var crc = new Crc32();
                        long written = 0;
                        while (true)
                        {
                            cancellation.ThrowIfCancellationRequested();
                            int count = zipStream.Read(buffer, 0, buffer.Length);
                            cancellation.ThrowIfCancellationRequested();
                            if (count == 0)
                                break;
                            if (count > item.Entry.Size - written || count > limits.MaxEntryBytes - written ||
                                count > limits.MaxTotalBytes - writtenTotal)
                                throw new InvalidDataException("Archive expanded beyond its declared size or resource limits.");
                            output.Write(buffer, 0, count);
                            crc.Update(new ArraySegment<byte>(buffer, 0, count));
                            written += count;
                            writtenTotal += count;
                        }
                        if (written != item.Entry.Size || crc.Value != item.Entry.Crc)
                            throw new InvalidDataException("Archive entry length or CRC mismatch.");
                    }
                }
                cancellation.ThrowIfCancellationRequested();
            }
        }

        /// <summary>
        /// Extract zip files in filename order: 0.zip, 1.zip ...
        /// </summary>
        /// <param name="currentBundleVer">filename to start from</param>
        /// <param name="sourceDir">Source folder</param>
        /// <param name="destinationDir">Folder to extract</param>
        /// <returns>Last extracted filename</returns>
        public static int ExtractAssetBundle(int currentBundleVer, string sourceDir, string destinationDir)
        {
            int maxExtracted = currentBundleVer;
            try
            {
                //wallpaper bundles filenames are 0.zip, 1.zip ...
                var sortedBundles = Directory.GetFiles(sourceDir).OrderBy(x => x);

                foreach (var item in sortedBundles)
                {
                    if (int.TryParse(Path.GetFileNameWithoutExtension(item), out int val))
                    {
                        if (val > maxExtracted)
                        {
                            // Existing files are not overwritten; staged bundle replacement is deferred.
                            ZipExtractFile(item, destinationDir, false);
                            maxExtracted = val;
                        }
                    }
                }
            }
            catch { /* TODO */ }
            return maxExtracted;
        }
    }
}
