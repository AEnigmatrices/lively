using Lively.Models;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Lively.Common.Helpers.Archive
{
    // Local project copies are bounded, non-overwriting operations. The caller
    // owns the destination; failure may leave new files, never delete old ones.
    public static class WallpaperFileTransfer
    {
        private sealed class Item
        {
            internal string Source;
            internal string Relative;
            internal bool Directory;
            internal long Length;
        }

        public static void CopyProject(string sourceDirectory, string destinationDirectory)
        {
            var source = ArchivePathPolicy.GetRoot(sourceDirectory);
            var destination = ArchivePathPolicy.GetRoot(destinationDirectory);
            if (Contains(source, destination) || Contains(destination, source))
                throw new InvalidDataException("Project source and destination must be disjoint.");
            ArchivePathPolicy.CheckDirectoryChain(source);
            ArchivePathPolicy.CheckDirectoryChain(destination);
            var plan = new List<Item>();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long total = 0;
            Collect(source, "", 0, plan, names, ref total);

            // Check all destinations before creating or copying anything.
            foreach (var item in plan)
            {
                var target = ArchivePathPolicy.Resolve(destination, item.Relative, item.Directory);
                ArchivePathPolicy.CheckDirectoryChain(Path.GetDirectoryName(target));
                ArchivePathPolicy.RequireMissing(target);
            }
            ArchivePathPolicy.CreateDirectory(destination);
            foreach (var item in plan)
            {
                var target = ArchivePathPolicy.Resolve(destination, item.Relative, item.Directory);
                if (item.Directory)
                {
                    ArchivePathPolicy.CheckDirectoryChain(item.Source);
                    ArchivePathPolicy.RequireMissing(target);
                    ArchivePathPolicy.CreateDirectory(target);
                }
                else
                    CopyChecked(item.Source, target, item.Length);
            }
        }

        private static bool Contains(string root, string path) =>
            string.Equals(root, path, StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

        private static void Collect(string directory, string prefix, int depth, List<Item> plan,
            HashSet<string> names, ref long total)
        {
            if (depth > 32)
                throw new InvalidDataException("Project directory depth exceeds policy.");
            ArchivePathPolicy.CheckDirectoryChain(directory);
            foreach (var path in Directory.EnumerateFileSystemEntries(directory))
            {
                var relative = prefix + Path.GetFileName(path);
                if (relative.Length > 1024 || plan.Count >= ArchiveExtractionLimits.Default.MaxEntries ||
                    !names.Add(relative))
                    throw new InvalidDataException("Project path count, length or collision exceeds policy.");
                var attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Project contains a redirected path.");
                bool isDirectory = (attributes & FileAttributes.Directory) != 0;
                long length = isDirectory ? 0 : new FileInfo(path).Length;
                if (length > ArchiveExtractionLimits.Default.MaxEntryBytes ||
                    length > ArchiveExtractionLimits.Default.MaxTotalBytes - total)
                    throw new InvalidDataException("Project content exceeds copy policy.");
                total += length;
                plan.Add(new Item { Source = path, Relative = relative, Directory = isDirectory, Length = length });
                if (isDirectory)
                    Collect(path, relative + "/", depth + 1, plan, names, ref total);
            }
        }

        public static void CopySingleFile(string sourceFile, string destinationDirectory)
        {
            var source = WallpaperMetadataPolicy.ResolveExternalFile(sourceFile);
            var root = ArchivePathPolicy.GetRoot(destinationDirectory);
            var destination = ArchivePathPolicy.Resolve(root, Path.GetFileName(source), false);
            var length = new FileInfo(source).Length;
            if (length > ArchiveExtractionLimits.Default.MaxEntryBytes)
                throw new InvalidDataException("File exceeds copy policy.");
            CopyChecked(source, destination, length);
        }

        private static void CopyChecked(string source, string target, long expected)
        {
            WallpaperMetadataPolicy.ResolveExternalFile(source);
            ArchivePathPolicy.CheckDirectoryChain(Path.GetDirectoryName(target));
            ArchivePathPolicy.RequireMissing(target);
            using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (input.Length != expected)
                    throw new InvalidDataException("Project source changed after preflight.");
                using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    var buffer = new byte[81920];
                    long copied = 0;
                    while (true)
                    {
                        int count = input.Read(buffer, 0, buffer.Length);
                        if (count == 0) break;
                        if (count > expected - copied)
                            throw new InvalidDataException("Project source grew during copy.");
                        output.Write(buffer, 0, count);
                        copied += count;
                    }
                    if (copied != expected)
                        throw new InvalidDataException("Project source was truncated during copy.");
                }
            }
        }

        // Path-only capture APIs still require a fresh checked leaf. This is
        // not an exclusive handle reservation or protection against races.
        public static string NewAssetPath(string folder, string extension)
        {
            if (extension != ".jpg" && extension != ".gif")
                throw new ArgumentException("Unsupported capture extension.");
            var root = ArchivePathPolicy.GetRoot(folder);
            ArchivePathPolicy.CheckDirectoryChain(root);
            var path = ArchivePathPolicy.Resolve(root, Guid.NewGuid().ToString("N") + extension, false);
            ArchivePathPolicy.RequireMissing(path);
            return path;
        }

        // Publish complete metadata from a new same-directory file. No
        // truncation of the previous metadata, and no destructive fallback.
        public static void WriteMetadata(string folder, LivelyInfoModel metadata, bool replace)
        {
            var root = ArchivePathPolicy.GetRoot(folder);
            ArchivePathPolicy.CheckDirectoryChain(root);
            if (metadata.IsAbsolutePath)
            {
                WallpaperMetadataPolicy.ValidateTypeAndSource(metadata);
                if (!WallpaperMetadataPolicy.IsOnline(metadata.Type))
                    WallpaperMetadataPolicy.ResolveExternalFile(metadata.FileName);
                WallpaperMetadataPolicy.ResolveLocalFile(root, Path.GetFileName(metadata.Thumbnail), false);
                WallpaperMetadataPolicy.ResolveLocalFile(root, Path.GetFileName(metadata.Preview), false);
            }
            else
                WallpaperMetadataPolicy.ValidatePortable(root, metadata, false);

            var target = WallpaperMetadataPolicy.ResolveLocalFile(root, "LivelyInfo.json", false);
            if (!replace)
                ArchivePathPolicy.RequireMissing(target);
            else if (!File.Exists(target))
                throw new FileNotFoundException("Existing wallpaper metadata is missing.", target);
            var bytes = new UTF8Encoding(false).GetBytes(JsonConvert.SerializeObject(metadata, Formatting.Indented,
                new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.None, NullValueHandling = NullValueHandling.Include }));
            if (bytes.Length > 1024 * 1024)
                throw new InvalidDataException("Wallpaper metadata exceeds policy.");
            var temporary = ArchivePathPolicy.Resolve(root, Guid.NewGuid().ToString("N") + ".metadata-pending", false);
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                output.Write(bytes, 0, bytes.Length);
                output.Flush(true);
            }
            ArchivePathPolicy.CheckDirectoryChain(root);
            WallpaperMetadataPolicy.ResolveLocalFile(root, Path.GetFileName(temporary), true);
            WallpaperMetadataPolicy.ResolveLocalFile(root, "LivelyInfo.json", false);
            if (replace)
                File.Replace(temporary, target, null);
            else
                File.Move(temporary, target);
        }
    }
}
