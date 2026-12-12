using Lively.Models;
using Lively.Models.Enums;
using Newtonsoft.Json;
using System;
using System.IO;

namespace Lively.Common.Helpers.Archive
{
    public static class WallpaperMetadataPolicy
    {
        private const long MaxMetadataBytes = 1024 * 1024;

        // Only direct children of the fork's two scanned folders may be
        // addressed by production playback/restoration/library paths.
        public static string RequireManagedEntry(string folder)
        {
            var path = ArchivePathPolicy.GetRoot(folder);
            var root = ArchivePathPolicy.GetRoot(ForkIdentity.DefaultLibraryDirectory);
            var parent = Path.GetDirectoryName(path);
            if (!string.Equals(parent, Path.Combine(root, Constants.CommonPartialPaths.WallpaperInstallDir), StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(parent, Path.Combine(root, Constants.CommonPartialPaths.WallpaperInstallTempDir), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Wallpaper entry is outside the managed fork library.");
            ArchivePathPolicy.CheckDirectoryChain(path);
            return path;
        }

        internal static bool IsInstalledEntry(string folder)
        {
            var root = ArchivePathPolicy.GetRoot(ForkIdentity.DefaultLibraryDirectory);
            return string.Equals(Path.GetDirectoryName(folder), Path.Combine(root, Constants.CommonPartialPaths.WallpaperInstallDir), StringComparison.OrdinalIgnoreCase);
        }

        public static LivelyInfoModel Read(string folder)
        {
            var path = ResolveLocalFile(folder, "LivelyInfo.json", false);
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length > MaxMetadataBytes)
                    throw new InvalidDataException("Wallpaper metadata exceeds policy.");
                using (var text = new StreamReader(stream))
                using (var reader = new JsonTextReader(text) { MaxDepth = 32 })
                {
                    try
                    {
                        var serializer = new JsonSerializer { TypeNameHandling = TypeNameHandling.None, CheckAdditionalContent = true };
                        return serializer.Deserialize<LivelyInfoModel>(reader) ??
                            throw new InvalidDataException("Wallpaper metadata is null.");
                    }
                    catch (JsonException e) { throw new InvalidDataException("Invalid wallpaper metadata.", e); }
                }
            }
        }

        internal static void ValidatePortable(string folder, LivelyInfoModel metadata, bool requireOptionalFiles)
        {
            if (metadata.IsAbsolutePath)
                throw new InvalidDataException("Portable wallpaper cannot reference external local files.");
            ValidateTypeAndSource(metadata);
            if (!IsOnline(metadata.Type))
                ResolveLocalFile(folder, metadata.FileName, true);
            if (!string.IsNullOrEmpty(metadata.Thumbnail))
                ResolveLocalFile(folder, metadata.Thumbnail, requireOptionalFiles);
            if (!string.IsNullOrEmpty(metadata.Preview))
                ResolveLocalFile(folder, metadata.Preview, requireOptionalFiles);
        }

        internal static void ValidateTypeAndSource(LivelyInfoModel metadata)
        {
            if (!Enum.IsDefined(typeof(WallpaperType), metadata.Type) ||
                string.IsNullOrWhiteSpace(metadata.FileName))
                throw new InvalidDataException("Invalid wallpaper metadata.");
            if (IsOnline(metadata.Type))
            {
                if (!Uri.TryCreate(metadata.FileName, UriKind.Absolute, out var url) ||
                    (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps) ||
                    string.IsNullOrEmpty(url.Host) || !string.IsNullOrEmpty(url.UserInfo))
                    throw new InvalidDataException("Online wallpaper must reference an HTTP(S) URL without credentials.");
            }
        }

        internal static bool IsOnline(WallpaperType type) =>
            type == WallpaperType.url || type == WallpaperType.videostream;

        // A missing optional file is still a valid historical reference.
        // Return the canonical candidate, but reject unsafe attributes even
        // for optional assets; consumers may preserve their missing fallback.
        internal static string ResolveLocalFile(string folder, string name, bool required)
        {
            if (string.IsNullOrEmpty(name))
            {
                if (required) throw new InvalidDataException("Wallpaper file reference is empty.");
                return null;
            }
            if (name.Length > 1024 || name.Split('/', '\\').Length > 33)
                throw new InvalidDataException("Wallpaper metadata path exceeds policy.");
            var root = ArchivePathPolicy.GetRoot(folder);
            var path = ArchivePathPolicy.Resolve(root, name, false);
            ArchivePathPolicy.CheckDirectoryChain(Path.GetDirectoryName(path));
            try { CheckRegularFile(path, required); }
            catch (FileNotFoundException e) { throw new InvalidDataException("Wallpaper metadata references a missing file.", e); }
            catch (DirectoryNotFoundException e) { throw new InvalidDataException("Wallpaper metadata references a missing file.", e); }
            return path;
        }

        internal static string ResolveExternalFile(string path)
        {
            // External references are retained for explicitly linked local
            // wallpapers, not for portable packages or arbitrary UNC paths.
            var fullPath = ArchivePathPolicy.GetRoot(path);
            if (!string.Equals(path, fullPath, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("External wallpaper requires a canonical local file path.");
            ArchivePathPolicy.CheckDirectoryChain(Path.GetDirectoryName(fullPath));
            CheckRegularFile(fullPath, true);
            return fullPath;
        }

        private static void CheckRegularFile(string path, bool required)
        {
            try
            {
                var attributes = File.GetAttributes(path);
                if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                    throw new InvalidDataException("Wallpaper reference must be a regular file.");
            }
            catch (FileNotFoundException) when (!required) { }
            catch (DirectoryNotFoundException) when (!required) { }
        }
    }
}
