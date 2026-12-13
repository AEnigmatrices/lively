using ICSharpCode.SharpZipLib.Zip;
using Lively.Common.Factories;
using Lively.Models;
using Lively.Models.Enums;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace Lively.Common.Helpers.Archive
{
    public static class ZipCreate
    {
        public class FileData
        {
            public List<string> Files { get; set; }
            public string ParentDirectory { get; set; }
        }

        private sealed class Item
        {
            internal string Source;
            internal string Name;
            internal long Length;
            internal byte[] Data;
        }

        private sealed class Plan
        {
            internal readonly List<Item> Items = new List<Item>();
            internal readonly List<string> Roots = new List<string>();
            private readonly Dictionary<string, bool> names = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            private long total;
            private int visited;

            internal void AddRoot(string folder)
            {
                ArchivePathPolicy.CheckDirectoryChain(folder);
                Roots.Add(folder);
            }

            internal void AddFile(string root, string file)
            {
                var full = WallpaperMetadataPolicy.ResolveExternalFile(file);
                if (!IsBelow(root, full))
                    throw new InvalidDataException("ZIP source file is outside its declared root.");
                Add(new Item { Source = full, Name = Relative(root, full), Length = new FileInfo(full).Length });
            }

            internal void AddBytes(string name, byte[] bytes) =>
                Add(new Item { Name = name, Length = bytes.Length, Data = bytes });

            internal void AddTree(string folder, bool replaceRootMetadata)
            {
                AddRoot(folder);
                Walk(folder, folder, 0, replaceRootMetadata);
            }

            private void Walk(string root, string folder, int depth, bool replaceRootMetadata)
            {
                if (depth > 32)
                    throw new InvalidDataException("ZIP source depth exceeds policy.");
                ArchivePathPolicy.CheckDirectoryChain(folder);
                foreach (var path in Directory.EnumerateFileSystemEntries(folder))
                {
                    if (++visited > ArchiveExtractionLimits.Default.MaxEntries)
                        throw new InvalidDataException("ZIP source path count exceeds policy.");
                    var attributes = File.GetAttributes(path);
                    if ((attributes & FileAttributes.ReparsePoint) != 0)
                        throw new InvalidDataException("ZIP source contains a redirected path.");
                    var relative = Relative(root, path);
                    // Validate directory names even if they contain no files.
                    ArchivePathPolicy.Resolve(root, relative, (attributes & FileAttributes.Directory) != 0);
                    if ((attributes & FileAttributes.Directory) != 0)
                        Walk(root, path, depth + 1, replaceRootMetadata);
                    else if (!(replaceRootMetadata && depth == 0 &&
                        (string.Equals(relative, "LivelyInfo.json", StringComparison.OrdinalIgnoreCase) ||
                         relative.EndsWith(".metadata-pending", StringComparison.OrdinalIgnoreCase))))
                        AddFile(root, path);
                }
            }

            private void Add(Item item)
            {
                if (item.Name.Length > 1024 || Encoding.UTF8.GetByteCount(item.Name) > 4096 ||
                    item.Name.Split('/').Length > 33 ||
                    Items.Count >= ArchiveExtractionLimits.Default.MaxEntries ||
                    item.Length < 0 || item.Length > ArchiveExtractionLimits.Default.MaxEntryBytes ||
                    item.Length > ArchiveExtractionLimits.Default.MaxTotalBytes - total)
                    throw new InvalidDataException("ZIP export exceeds resource policy.");

                // Resolve using a fixed synthetic root for name validation.
                ArchivePathPolicy.Resolve(@"C:\ArchiveNameValidation", item.Name, false);
                var segments = item.Name.Split('/');
                var current = "";
                for (int i = 0; i < segments.Length; i++)
                {
                    current = current.Length == 0 ? segments[i] : current + "/" + segments[i];
                    bool directory = i != segments.Length - 1;
                    if (names.TryGetValue(current, out bool prior) && (!directory || !prior))
                        throw new InvalidDataException("Duplicate or conflicting ZIP output path.");
                    names[current] = directory;
                    if (names.Count > 50000)
                        throw new InvalidDataException("ZIP output path count exceeds policy.");
                }
                total += item.Length;
                Items.Add(item);
            }
        }

        private static bool IsBelow(string root, string path) =>
            path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

        private static string Relative(string root, string path)
        {
            if (!IsBelow(root, path))
                throw new InvalidDataException("ZIP source is outside its root.");
            return path.Substring(root.Length + 1).Replace('\\', '/');
        }

        public static void CreateZip(string outPathname, List<string> folders)
        {
            var plan = new Plan();
            foreach (var folder in folders)
                plan.AddTree(ArchivePathPolicy.GetRoot(folder), false);
            Publish(outPathname, plan);
        }

        public static void CreateZip(string outPathname, List<FileData> fileData)
        {
            var plan = new Plan();
            foreach (var group in fileData)
            {
                var root = ArchivePathPolicy.GetRoot(group.ParentDirectory);
                plan.AddRoot(root);
                foreach (var file in group.Files)
                    plan.AddFile(root, file);
            }
            Publish(outPathname, plan);
        }

        // Production caller supplies a validated managed entry. This generic
        // helper also serves synthetic test roots without launching a player.
        public static void ExportWallpaper(string entryDirectory, string outPathname)
        {
            var root = ArchivePathPolicy.GetRoot(entryDirectory);
            var model = new WallpaperLibraryFactory().CreateFromDirectory(root);
            var original = model.LivelyInfo;
            var metadata = new LivelyInfoModel(original) { AppVersion = original.AppVersion, IsAbsolutePath = false };
            var plan = new Plan();
            plan.AddRoot(root);
            if (!original.IsAbsolutePath && !WallpaperMetadataPolicy.IsOnline(original.Type))
            {
                // Preserve the actual package root even for nested main files.
                plan.AddTree(root, true);
                if (model.ThumbnailPath == null) metadata.Thumbnail = null;
                if (model.PreviewClipPath == null) metadata.Preview = null;
            }
            else
            {
                if (!WallpaperMetadataPolicy.IsOnline(original.Type))
                {
                    var source = WallpaperMetadataPolicy.ResolveExternalFile(model.FilePath);
                    var parent = Path.GetDirectoryName(source);
                    metadata.FileName = Path.GetFileName(source);
                    if (original.Type == WallpaperType.video || original.Type == WallpaperType.gif || original.Type == WallpaperType.picture)
                    {
                        plan.AddRoot(parent);
                        plan.AddFile(parent, source);
                    }
                    else
                        plan.AddTree(ArchivePathPolicy.GetRoot(parent), false);
                }
                // For linked/online wallpapers export only selected preview
                // assets from the managed entry, not its unrelated files.
                metadata.Thumbnail = AddAsset(plan, root, model.ThumbnailPath);
                metadata.Preview = AddAsset(plan, root, model.PreviewClipPath);
            }
            var bytes = new UTF8Encoding(false).GetBytes(JsonConvert.SerializeObject(metadata, Formatting.Indented,
                new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.None, NullValueHandling = NullValueHandling.Include }));
            if (bytes.Length > 1024 * 1024)
                throw new InvalidDataException("Wallpaper metadata exceeds export policy.");
            plan.AddBytes("LivelyInfo.json", bytes);
            Publish(outPathname, plan);
        }

        private static string AddAsset(Plan plan, string root, string path)
        {
            if (path == null) return null;
            plan.AddFile(root, path);
            return Relative(root, path);
        }

        private static void Publish(string outPathname, Plan plan)
        {
            var output = ArchivePathPolicy.GetRoot(outPathname);
            if (!string.Equals(Path.GetExtension(output), ".zip", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Export destination must have a ZIP extension.");
            var parent = Path.GetDirectoryName(output);
            if (parent.Length == 3 && parent[1] == ':')
                throw new InvalidDataException("Export into a drive root is not supported.");
            ArchivePathPolicy.CheckDirectoryChain(parent);
            output = ArchivePathPolicy.Resolve(parent, Path.GetFileName(output), false);
            foreach (var root in plan.Roots)
                if (IsBelow(root, output) || string.Equals(root, output, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("ZIP output must be outside its source trees.");
            ArchivePathPolicy.RequireMissing(output);
            var pending = ArchivePathPolicy.Resolve(parent, Guid.NewGuid().ToString("N") + ".zip-pending", false);
            using (var stream = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                using (var zip = new ZipOutputStream(stream) { IsStreamOwner = false, UseZip64 = UseZip64.Off })
                {
                    zip.SetLevel(9);
                    var buffer = new byte[81920];
                    foreach (var item in plan.Items)
                    {
                        zip.PutNextEntry(new ZipEntry(item.Name) { Size = item.Length, DateTime = new DateTime(2000, 1, 1) });
                        if (item.Data != null)
                            zip.Write(item.Data, 0, item.Data.Length);
                        else
                        {
                            WallpaperMetadataPolicy.ResolveExternalFile(item.Source);
                            using (var input = new FileStream(item.Source, FileMode.Open, FileAccess.Read, FileShare.Read))
                            {
                                if (input.Length != item.Length)
                                    throw new InvalidDataException("ZIP source changed after preflight.");
                                long copied = 0;
                                while (true)
                                {
                                    int count = input.Read(buffer, 0, buffer.Length);
                                    if (count == 0) break;
                                    if (count > item.Length - copied)
                                        throw new InvalidDataException("ZIP source grew during export.");
                                    zip.Write(buffer, 0, count);
                                    copied += count;
                                    CheckOutputLength(stream);
                                }
                                if (copied != item.Length)
                                    throw new InvalidDataException("ZIP source was truncated during export.");
                            }
                        }
                        zip.CloseEntry();
                        CheckOutputLength(stream);
                    }
                    zip.Finish();
                }
                CheckOutputLength(stream);
                stream.Flush(true);
            }
            // Verify the completed directory against the same input policy
            // as import. This is not a second full CRC/decompression pass.
            using (var input = new FileStream(pending, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var zip = ArchiveDirectoryBudget.Open(input, ArchiveExtractionLimits.Default, CancellationToken.None))
            {
                if (zip.Count != plan.Items.Count)
                    throw new InvalidDataException("ZIP output entry count mismatch.");
            }
            ArchivePathPolicy.CheckDirectoryChain(parent);
            WallpaperMetadataPolicy.ResolveExternalFile(pending);
            ArchivePathPolicy.RequireMissing(output);
            File.Move(pending, output);
            // Failure deliberately retains an unpublished .zip-pending file.
            // No guessed-path deletion or overwrite fallback.
        }

        private static void CheckOutputLength(Stream stream)
        {
            if (stream.Length > ArchiveExtractionLimits.Default.MaxArchiveBytes)
                throw new InvalidDataException("ZIP output exceeds compressed size policy.");
        }
    }
}
