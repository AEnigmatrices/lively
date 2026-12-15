using Lively.Models;
using Lively.Models.Enums;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.IO;
using System.Text;

namespace Lively.Common.Helpers.Archive
{
    // Local project copies are bounded, non-overwriting operations. The caller
    // owns the destination; rollback is limited to this attempt's new paths.
    public static class WallpaperFileTransfer
    {
        private sealed class Item
        {
            internal string Source;
            internal string Relative;
            internal bool Directory;
            internal long Length;
        }

        public static void CopyProject(string sourceDirectory, string destinationDirectory) =>
            ExecuteCopy(owned => CopyProjectCore(sourceDirectory, destinationDirectory, owned));

        private static void CopyProjectCore(string sourceDirectory, string destinationDirectory, List<Item> owned)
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
                    if (!CreateDirectoryW(target, IntPtr.Zero))
                        throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not allocate copied project directory.");
                    owned.Add(new Item { Source = target, Directory = true });
                    ArchivePathPolicy.CheckDirectoryChain(target);
                }
                else
                    CopyChecked(item.Source, target, item.Length, owned);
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

        public static void CopySingleFile(string sourceFile, string destinationDirectory) =>
            ExecuteCopy(owned => CopySingleFileCore(sourceFile, destinationDirectory, owned));

        private static void CopySingleFileCore(string sourceFile, string destinationDirectory, List<Item> owned)
        {
            var source = WallpaperMetadataPolicy.ResolveExternalFile(sourceFile);
            var root = ArchivePathPolicy.GetRoot(destinationDirectory);
            var destination = ArchivePathPolicy.Resolve(root, Path.GetFileName(source), false);
            var length = new FileInfo(source).Length;
            if (length > ArchiveExtractionLimits.Default.MaxEntryBytes)
                throw new InvalidDataException("File exceeds copy policy.");
            CopyChecked(source, destination, length, owned);
        }

        private static void CopyChecked(string source, string target, long expected, List<Item> owned)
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
                    owned.Add(new Item { Source = target });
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
                    output.Flush(flushToDisk: true);
                }
            }
        }

        private static void ExecuteCopy(Action<List<Item>> action, Func<bool> canRollback = null)
        {
            var owned = new List<Item>();
            try { action(owned); }
            catch (Exception original)
            {
                try
                {
                    if (canRollback != null && !canRollback())
                        throw new IOException("Metadata state changed or could not be confirmed; copied content was retained.");
                    // Reverse creation order; never recursively remove a directory
                    // or remove a pre-existing path. Refuse redirected paths.
                    for (int i = owned.Count - 1; i >= 0; i--)
                    {
                        var item = owned[i];
                        ArchivePathPolicy.CheckDirectoryChain(Path.GetDirectoryName(item.Source));
                        var attributes = File.GetAttributes(item.Source);
                        if ((attributes & FileAttributes.ReparsePoint) != 0 ||
                            ((attributes & FileAttributes.Directory) != 0) != item.Directory)
                            throw new InvalidDataException("Copied path changed before rollback.");
                        if (item.Directory)
                            Directory.Delete(item.Source, false);
                        else
                            File.Delete(item.Source);
                    }
                }
                catch (Exception cleanup)
                {
                    throw new AggregateException("Wallpaper copy failed and rollback could not safely finish.", original, cleanup);
                }
                throw;
            }
        }

        // Keep the established root-relative project layout. Only publish the
        // portable document after all new assets are copied and flushed.
        // If publication throws, roll back only while the prior metadata
        // bytes can still be confirmed. This is not a multi-writer CAS.
        public static LivelyInfoModel ConvertLinkedPackage(string folderPath, LivelyInfoModel metadata)
        {
            if (!metadata.IsAbsolutePath)
                return metadata;

            var folder = ArchivePathPolicy.GetRoot(folderPath);
            WallpaperMetadataPolicy.ValidateTypeAndSource(metadata);
            var target = WallpaperMetadataPolicy.ResolveLocalFile(folder, "LivelyInfo.json", true);
            var before = ReadMetadataBytes(target);
            var candidate = new LivelyInfoModel(metadata) { AppVersion = metadata.AppVersion };
            if (!WallpaperMetadataPolicy.IsOnline(candidate.Type))
                WallpaperMetadataPolicy.ResolveExternalFile(candidate.FileName);
            var thumbnail = WallpaperMetadataPolicy.ResolveLocalFile(folder, Path.GetFileName(candidate.Thumbnail), false);
            var preview = WallpaperMetadataPolicy.ResolveLocalFile(folder, Path.GetFileName(candidate.Preview), false);
            candidate.Thumbnail = File.Exists(thumbnail) ? Path.GetFileName(thumbnail) : null;
            candidate.Preview = File.Exists(preview) ? Path.GetFileName(preview) : null;
            ExecuteCopy(owned =>
            {
                switch (candidate.Type)
                {
                    case WallpaperType.video:
                    case WallpaperType.gif:
                    case WallpaperType.picture:
                        CopySingleFileCore(candidate.FileName, folder, owned);
                        candidate.FileName = Path.GetFileName(candidate.FileName);
                        break;
                    case WallpaperType.unityaudio:
                    case WallpaperType.app:
                    case WallpaperType.web:
                    case WallpaperType.webaudio:
                    case WallpaperType.bizhawk:
                    case WallpaperType.unity:
                    case WallpaperType.godot:
                        CopyProjectCore(Path.GetDirectoryName(candidate.FileName), folder, owned);
                        candidate.FileName = Path.GetFileName(candidate.FileName);
                        break;
                    case WallpaperType.url:
                    case WallpaperType.videostream:
                        break;
                    default:
                        throw new InvalidDataException("Unsupported wallpaper type for portable conversion.");
                }
                candidate.IsAbsolutePath = false;
                // Check that the original document is still present before
                // starting publication; no external writer lock is implied.
                if (!before.AsSpan().SequenceEqual(ReadMetadataBytes(target)))
                    throw new IOException("Wallpaper metadata changed during copy.");
                WriteMetadata(folder, candidate, true);
            }, () => before.AsSpan().SequenceEqual(ReadMetadataBytes(
                WallpaperMetadataPolicy.ResolveLocalFile(folder, "LivelyInfo.json", true))));
            return candidate;
        }

        private static byte[] ReadMetadataBytes(string path)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length > 1024 * 1024)
                throw new InvalidDataException("Wallpaper metadata exceeds policy.");
            var bytes = new byte[(int)stream.Length];
            stream.ReadExactly(bytes);
            return bytes;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CreateDirectoryW(string lpPathName, IntPtr lpSecurityAttributes);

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
