using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;

namespace Lively.Common.Helpers.Archive
{
    // A new interactive session is not a managed library entry until its
    // preview is committed, its player is cleaned up and Publish succeeds.
    // The production caller supplies the verified default fork library.
    public static class InteractiveWallpaperStorage
    {
        private static string StageParent(string root) => Path.Combine(root, "SaveData", "creation-staging");

        public static string Allocate(string libraryRoot)
        {
            var root = ArchivePathPolicy.GetRoot(libraryRoot);
            var parent = StageParent(root);
            ArchivePathPolicy.CreateDirectory(parent);
            var stage = Path.Combine(parent, Guid.NewGuid().ToString("N"));
            ArchivePathPolicy.CheckDirectoryChain(parent);
            if (!CreateDirectoryW(stage, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not allocate wallpaper creation stage.");
            return RequireStage(root, stage);
        }

        public static string RequireStage(string libraryRoot, string stagePath)
        {
            var root = ArchivePathPolicy.GetRoot(libraryRoot);
            var stage = ArchivePathPolicy.GetRoot(stagePath);
            if (!string.Equals(Path.GetDirectoryName(stage), StageParent(root), StringComparison.OrdinalIgnoreCase) ||
                !Guid.TryParseExact(Path.GetFileName(stage), "N", out _))
                throw new InvalidDataException("Wallpaper creation path is outside the staging area.");
            ArchivePathPolicy.CheckDirectoryChain(stage);
            if (!Directory.Exists(stage))
                throw new DirectoryNotFoundException("Wallpaper creation stage no longer exists.");
            return stage;
        }

        // Called only after the owning preview player has been closed and
        // disposed. A failed publication leaves the original stage in place.
        public static string Publish(string libraryRoot, string stagePath)
        {
            var root = ArchivePathPolicy.GetRoot(libraryRoot);
            var stage = RequireStage(root, stagePath);
            var metadata = WallpaperMetadataPolicy.Read(stage);
            WallpaperMetadataPolicy.ValidatePortable(stage, metadata, true);
            if (!WallpaperMetadataPolicy.IsOnline(metadata.Type))
                FlushAsset(stage, metadata.FileName);
            if (!string.IsNullOrEmpty(metadata.Thumbnail))
                FlushAsset(stage, metadata.Thumbnail);
            if (!string.IsNullOrEmpty(metadata.Preview))
                FlushAsset(stage, metadata.Preview);

            var installed = Path.Combine(root, Constants.CommonPartialPaths.WallpaperInstallTempDir);
            ArchivePathPolicy.CreateDirectory(installed);
            var destination = Path.Combine(installed, Path.GetFileName(stage));
            RequireStage(root, stage);
            ArchivePathPolicy.RequireMissing(destination);
            // Preserve the stage basename, including customization identity.
            Directory.Move(stage, destination);
            return destination;
        }

        private static void FlushAsset(string stage, string name)
        {
            var path = WallpaperMetadataPolicy.ResolveLocalFile(stage, name, true);
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None);
            stream.Flush(flushToDisk: true);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CreateDirectoryW(string lpPathName, IntPtr lpSecurityAttributes);
    }
}
