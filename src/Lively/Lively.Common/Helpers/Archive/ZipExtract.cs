using ICSharpCode.SharpZipLib.Core;
using ICSharpCode.SharpZipLib.Zip;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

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
        /// Caller-owned staging and resource budgets are separate requirements.
        /// </summary>
        public static void ZipExtractFile(string archivePath, string outFolder, bool isLivelyFile)
        {
            var root = ArchivePathPolicy.GetRoot(outFolder);
            ArchivePathPolicy.CheckDirectoryChain(root);
            using (Stream fsInput = File.OpenRead(archivePath))
            using (var zf = new ZipFile(fsInput))
            {
                var paths = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                var explicitPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var plan = new List<PlannedEntry>();
                bool hasMetadata = false;
                foreach (ZipEntry entry in zf)
                {
                    if ((!entry.IsDirectory && !entry.IsFile) || entry.IsCrypted)
                        throw new InvalidDataException("Unsupported archive entry type.");
                    ArchivePathPolicy.CheckEntryAttributes(entry.ExternalFileAttributes, entry.IsDirectory);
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

                ArchivePathPolicy.CreateDirectory(root);
                var buffer = new byte[8192];
                foreach (var item in plan)
                {
                    if (item.Entry.IsDirectory)
                    {
                        ArchivePathPolicy.CreateDirectory(item.Path);
                        continue;
                    }

                    ArchivePathPolicy.CreateDirectory(Path.GetDirectoryName(item.Path));
                    ArchivePathPolicy.RequireMissing(item.Path);
                    using (var zipStream = zf.GetInputStream(item.Entry))
                    using (Stream output = new FileStream(item.Path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        StreamUtils.Copy(zipStream, output, buffer);
                }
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
