using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;

namespace Lively.Common.Helpers.Archive
{
    // Caller supplies a trusted library root. Production must first require
    // the default fork library; tests use disposable synthetic roots.
    public static class ManagedWallpaperStorage
    {
        public static string AllocateLinkedEntry(string libraryRoot)
        {
            var root = ArchivePathPolicy.GetRoot(libraryRoot);
            var parent = Path.Combine(root, Constants.CommonPartialPaths.WallpaperInstallTempDir);
            ArchivePathPolicy.CreateDirectory(parent);
            var entry = Path.Combine(parent, Guid.NewGuid().ToString("N"));
            if (!CreateDirectoryW(entry, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not allocate a fresh linked wallpaper directory.");
            ArchivePathPolicy.CheckDirectoryChain(entry);
            return entry;
        }

        // Removal is a same-library move, not recursive deletion. No file
        // within the entry or external reference is opened or traversed.
        // Customization data remains untouched for later recovery.
        public static string RetireEntry(string libraryRoot, string entryPath)
        {
            var root = ArchivePathPolicy.GetRoot(libraryRoot);
            var entry = ArchivePathPolicy.GetRoot(entryPath);
            var parent = Path.GetDirectoryName(entry);
            if (!string.Equals(parent, Path.Combine(root, Constants.CommonPartialPaths.WallpaperInstallDir), StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(parent, Path.Combine(root, Constants.CommonPartialPaths.WallpaperInstallTempDir), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Only direct managed wallpaper entries may be removed.");
            ArchivePathPolicy.CheckDirectoryChain(entry);
            if (!Directory.Exists(entry))
                throw new DirectoryNotFoundException("Wallpaper entry no longer exists.");
            var recovery = Path.Combine(root, "SaveData", "removed");
            ArchivePathPolicy.CreateDirectory(recovery);
            // A fresh container keeps the original entry name and records
            // the former parent type in the destination's directory name.
            var container = Path.Combine(recovery,
                (string.Equals(parent, Path.Combine(root, Constants.CommonPartialPaths.WallpaperInstallDir), StringComparison.OrdinalIgnoreCase)
                    ? "installed-" : "linked-") + Guid.NewGuid().ToString("N"));
            if (!CreateDirectoryW(container, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not allocate wallpaper recovery directory.");
            var destination = Path.Combine(container, Path.GetFileName(entry));
            ArchivePathPolicy.CheckDirectoryChain(entry);
            ArchivePathPolicy.CheckDirectoryChain(container);
            ArchivePathPolicy.RequireMissing(destination);
            // If move fails, retain the empty recovery container rather than
            // guessing ownership during cleanup. No overwrite or copy fallback.
            Directory.Move(entry, destination);
            return destination;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CreateDirectoryW(string lpPathName, IntPtr lpSecurityAttributes);
    }
}
