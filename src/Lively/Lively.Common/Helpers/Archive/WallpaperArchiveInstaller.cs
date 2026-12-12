using Lively.Models;
using Lively.Models.Enums;
using Lively.Common.Helpers.Storage;
using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Lively.Common.Helpers.Archive
{
    public static class WallpaperArchiveInstaller
    {
        private const long MaxMetadataBytes = 1024 * 1024;

        // Production callers must use the isolated default root until custom
        // library path and relocation policies are verified.
        public static string RequireDefaultLibrary(string configuredRoot)
        {
            var root = ArchivePathPolicy.GetRoot(configuredRoot);
            var expected = ArchivePathPolicy.GetRoot(ForkIdentity.DefaultLibraryDirectory);
            if (!string.Equals(root, expected, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("ZIP installation requires the default fork library directory.");
            ArchivePathPolicy.CheckDirectoryChain(root);
            return root;
        }

        // The caller supplies a trusted, isolated library root; tests use
        // disposable synthetic roots. Never pass an untrusted metadata path.
        public static string InstallIntoLibrary(string archivePath, string libraryRoot, CancellationToken cancellation = default)
        {
            cancellation.ThrowIfCancellationRequested();
            var root = ArchivePathPolicy.GetRoot(libraryRoot);
            var installed = Path.Combine(root, Constants.CommonPartialPaths.WallpaperInstallDir);
            // Not under either of the scanned wallpaper directories.
            var stagingParent = Path.Combine(root, "SaveData", "archive-staging");
            ArchivePathPolicy.CheckDirectoryChain(installed);
            ArchivePathPolicy.CreateDirectory(stagingParent);

            var name = Guid.NewGuid().ToString("N");
            var stage = Path.Combine(stagingParent, name);
            var destination = Path.Combine(installed, name);
            ArchivePathPolicy.CheckDirectoryChain(stagingParent);
            // Unlike Directory.CreateDirectory, this fails if the leaf already
            // exists. Only clean up a directory we successfully created.
            if (!CreateDirectoryW(stage, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not allocate wallpaper staging directory.");

            bool committed = false;
            try
            {
                ZipExtract.ZipExtractFile(archivePath, stage, true, ArchiveExtractionLimits.Default, cancellation);
                ValidateMetadata(stage);
                cancellation.ThrowIfCancellationRequested();
                ArchivePathPolicy.CreateDirectory(installed);
                ArchivePathPolicy.CheckDirectoryChain(stage);
                ArchivePathPolicy.RequireMissing(destination);
                // Same-library directory move; never merge or replace an
                // existing directory. No cancellation after the commit.
                Directory.Move(stage, destination);
                committed = true;
                return destination;
            }
            catch (Exception original)
            {
                if (!committed)
                {
                    try
                    {
                        RemoveOwnedStage(stage);
                    }
                    catch (Exception cleanup)
                    {
                        throw new AggregateException("Wallpaper staging failed and cleanup could not safely finish.", original, cleanup);
                    }
                }
                throw;
            }
        }

        private static void ValidateMetadata(string stage)
        {
            var metadataPath = RequireContainedFile(stage, "LivelyInfo.json");
            if (new FileInfo(metadataPath).Length > MaxMetadataBytes)
                throw new InvalidDataException("Wallpaper metadata exceeds policy.");
            LivelyInfoModel metadata;
            try
            {
                metadata = JsonStorage<LivelyInfoModel>.LoadData(metadataPath);
            }
            catch (Exception e) when (e is Newtonsoft.Json.JsonException || e is ArgumentNullException)
            {
                throw new InvalidDataException("Invalid wallpaper metadata.", e);
            }

            if (metadata.IsAbsolutePath || !Enum.IsDefined(typeof(WallpaperType), metadata.Type) ||
                string.IsNullOrWhiteSpace(metadata.FileName))
                throw new InvalidDataException("Invalid portable wallpaper metadata.");

            if (metadata.Type == WallpaperType.url || metadata.Type == WallpaperType.videostream)
            {
                if (!Uri.TryCreate(metadata.FileName, UriKind.Absolute, out var url) ||
                    (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps) ||
                    string.IsNullOrEmpty(url.Host) || !string.IsNullOrEmpty(url.UserInfo))
                    throw new InvalidDataException("Online wallpaper must reference an HTTP(S) URL without credentials.");
            }
            else
                RequireContainedFile(stage, metadata.FileName);

            if (!string.IsNullOrEmpty(metadata.Thumbnail))
                RequireContainedFile(stage, metadata.Thumbnail);
            if (!string.IsNullOrEmpty(metadata.Preview))
                RequireContainedFile(stage, metadata.Preview);
        }

        private static string RequireContainedFile(string stage, string name)
        {
            if (name.Length > 1024)
                throw new InvalidDataException("Wallpaper metadata path exceeds policy.");
            var path = ArchivePathPolicy.Resolve(stage, name, false);
            ArchivePathPolicy.CheckDirectoryChain(Path.GetDirectoryName(path));
            try
            {
                var attributes = File.GetAttributes(path);
                if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                    throw new InvalidDataException("Wallpaper metadata must reference a regular file.");
            }
            catch (FileNotFoundException e) { throw new InvalidDataException("Wallpaper metadata references a missing file.", e); }
            catch (DirectoryNotFoundException e) { throw new InvalidDataException("Wallpaper metadata references a missing file.", e); }
            return path;
        }

        private static void RemoveOwnedStage(string directory)
        {
            ArchivePathPolicy.CheckDirectoryChain(directory);
            // Avoid recursive Directory.Delete on a tree with unknown links.
            // Fail visibly if a link or unexpected path appears. This is
            // attribute-based, not an atomic defense against concurrent swaps.
            foreach (var path in Directory.EnumerateFileSystemEntries(directory))
            {
                var attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Refusing to clean a redirected staging path.");
                if ((attributes & FileAttributes.Directory) != 0)
                    RemoveOwnedStage(path);
                else
                    File.Delete(path);
            }
            Directory.Delete(directory, false);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CreateDirectoryW(string lpPathName, IntPtr lpSecurityAttributes);
    }
}
