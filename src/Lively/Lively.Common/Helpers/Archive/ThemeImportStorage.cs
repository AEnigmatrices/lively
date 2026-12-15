using Lively.Common.Helpers.Storage;
using Lively.Models;
using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;

namespace Lively.Common.Helpers.Archive
{
    // Import into a fresh private stage outside the enumerated theme root.
    // Production supplies the isolated fork theme root; tests use temp roots.
    public static class ThemeImportStorage
    {
        public static ThemeModel ImportPicture(string themeRoot, string sourceFile, string name, string description)
        {
            var root = ArchivePathPolicy.GetRoot(themeRoot);
            var source = WallpaperMetadataPolicy.ResolveExternalFile(sourceFile);
            var leaf = Path.GetFileName(source);
            if (string.Equals(leaf, "theme.json", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Theme asset conflicts with the metadata name.");

            ArchivePathPolicy.CheckDirectoryChain(root);
            var stagingParent = Path.Combine(Path.GetDirectoryName(root), ".theme-staging");
            ArchivePathPolicy.CreateDirectory(stagingParent);
            var id = Guid.NewGuid().ToString("N");
            var stage = Path.Combine(stagingParent, id);
            var destination = Path.Combine(root, id);
            ArchivePathPolicy.CheckDirectoryChain(stagingParent);
            if (!CreateDirectoryW(stage, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not allocate theme staging directory.");

            try
            {
                WallpaperFileTransfer.CopySingleFile(source, stage);
                var asset = WallpaperMetadataPolicy.ResolveLocalFile(stage, leaf, true);
                using (var stream = new FileStream(asset, FileMode.Open, FileAccess.Write, FileShare.None))
                    stream.Flush(flushToDisk: true);

                var metadata = new ThemeModel(file: leaf, preview: leaf, type: ThemeType.picture,
                    name: name, description: description, contact: null, license: null, accentColor: null, tags: null);
                var metadataPath = ArchivePathPolicy.Resolve(stage, "theme.json", false);
                JsonStorage<ThemeModel>.StoreData(metadataPath, metadata, replaceExisting: false);
                var validated = JsonStorage<ThemeModel>.LoadData(
                    WallpaperMetadataPolicy.ResolveLocalFile(stage, "theme.json", true));
                WallpaperMetadataPolicy.ResolveLocalFile(stage, validated.File, true);
                WallpaperMetadataPolicy.ResolveLocalFile(stage, validated.Preview, true);
                if (validated.Type != ThemeType.picture || validated.File != leaf || validated.Preview != leaf)
                    throw new InvalidDataException("Staged theme metadata does not match the imported picture.");

                var result = new ThemeModel(validated)
                {
                    File = Path.Combine(destination, leaf),
                    Preview = Path.Combine(destination, leaf),
                    DirectoryPath = destination,
                    IsEditable = true
                };
                ArchivePathPolicy.CreateDirectory(root);
                ArchivePathPolicy.CheckDirectoryChain(stage);
                ArchivePathPolicy.RequireMissing(destination);
                Directory.Move(stage, destination);
                return result;
            }
            catch (Exception original)
            {
                try { WallpaperArchiveInstaller.RemoveOwnedStage(stage); }
                catch (Exception cleanup)
                {
                    throw new AggregateException("Theme import failed and staging cleanup could not safely finish.", original, cleanup);
                }
                throw;
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CreateDirectoryW(string lpPathName, IntPtr lpSecurityAttributes);
    }
}
