using Lively.Models;
using Newtonsoft.Json;
using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;

namespace Lively.Common.Helpers.Archive
{
    // The trusted theme root supplies deletion authority, never a metadata
    // asset path. Embedded themes have a separate read-only entry point.
    public static class ManagedThemeStorage
    {
        public static string RequireManagedDirectory(string themeRoot, string entryPath)
        {
            var root = ArchivePathPolicy.GetRoot(themeRoot);
            var entry = ArchivePathPolicy.GetRoot(entryPath);
            if (!string.Equals(Path.GetDirectoryName(entry), root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Theme entry is outside the managed theme directory.");
            ArchivePathPolicy.CheckDirectoryChain(entry);
            if (!Directory.Exists(entry))
                throw new DirectoryNotFoundException("Theme directory no longer exists.");
            return entry;
        }

        public static ThemeModel ReadManaged(string themeRoot, string entryPath) =>
            ReadPortable(RequireManagedDirectory(themeRoot, entryPath), true);

        // Caller must supply a validated managed wallpaper entry. Never
        // interpret a wallpaper-provided theme as an editable user theme.
        public static ThemeModel ReadEmbedded(string wallpaperEntry)
        {
            var entry = ArchivePathPolicy.GetRoot(wallpaperEntry);
            ArchivePathPolicy.CheckDirectoryChain(entry);
            return ReadPortable(Path.Combine(entry, "lively_theme"), false);
        }

        private static ThemeModel ReadPortable(string folder, bool editable)
        {
            var root = ArchivePathPolicy.GetRoot(folder);
            var metadata = WallpaperMetadataPolicy.ResolveLocalFile(root, "theme.json", true);
            using var stream = new FileStream(metadata, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length > 1024 * 1024)
                throw new InvalidDataException("Theme metadata exceeds policy.");
            using var text = new StreamReader(stream);
            using var reader = new JsonTextReader(text) { MaxDepth = 32 };
            ThemeModel theme;
            try
            {
                theme = new JsonSerializer { TypeNameHandling = TypeNameHandling.None, CheckAdditionalContent = true }
                    .Deserialize<ThemeModel>(reader);
            }
            catch (JsonException error)
            {
                throw new InvalidDataException("Invalid theme metadata.", error);
            }
            if (theme == null || !Enum.IsDefined(typeof(ThemeType), theme.Type))
                throw new InvalidDataException("Invalid theme metadata.");
            var asset = WallpaperMetadataPolicy.ResolveLocalFile(root, theme.File, true);
            var preview = WallpaperMetadataPolicy.ResolveLocalFile(root, theme.Preview, false) ?? asset;
            return new ThemeModel(theme)
            {
                File = asset,
                Preview = preview,
                DirectoryPath = root,
                IsEditable = editable
            };
        }

        public static string Retire(string themeRoot, string entryPath)
        {
            var entry = RequireManagedDirectory(themeRoot, entryPath);
            var root = ArchivePathPolicy.GetRoot(themeRoot);
            // A sibling recovery area is not enumerated as installed themes.
            var recovery = Path.Combine(Path.GetDirectoryName(root), ".theme-removed");
            ArchivePathPolicy.CreateDirectory(recovery);
            var container = Path.Combine(recovery, Guid.NewGuid().ToString("N"));
            if (!CreateDirectoryW(container, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not allocate theme recovery directory.");
            var destination = Path.Combine(container, Path.GetFileName(entry));
            RequireManagedDirectory(root, entry);
            ArchivePathPolicy.CheckDirectoryChain(container);
            ArchivePathPolicy.RequireMissing(destination);
            // No traversal of entry contents, no recursive delete, no copy
            // fallback; preserve an empty recovery container on move failure.
            Directory.Move(entry, destination);
            return destination;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CreateDirectoryW(string lpPathName, IntPtr lpSecurityAttributes);
    }
}
