using Lively.Models;
using System;
using System.IO;

namespace Lively.Common.Helpers.Archive
{
    // Fixed startup layout. No recursive deletion, relocation or user data
    // migration. Checks current filesystem attributes, not concurrent races.
    public static class StartupStoragePolicy
    {
        private static readonly string[] DataDirectories =
        {
            "logs", "UI", "Themes", "temp", "Cef", "Mpv", "WebView2", "Screenshots",
            "Library/wallpapers", "Library/SaveData/wptmp", "Library/SaveData/wpdata",
            "Library/SaveData/archive-staging", "Library/SaveData/removed"
        };
        private static readonly string[] TemporaryDirectories = { "themes", "CEF" };
        private static readonly string[] KnownFiles =
        {
            "Settings.json", "AppRules.json", "WallpaperLayout.json", "ScreenSaverLayout.json",
            "MusicAppExclusionRules.json", "WeatherSettings.json",
            "Mpv/LivelyProperties.json", "Mpv/LivelyProperties.loc.json"
        };

        public static string RequireDefaultLibrary(string configuredRoot)
        {
            return WallpaperArchiveInstaller.RequireDefaultLibrary(configuredRoot);
        }

        public static void PrepareForkStorage() =>
            PrepareStorage(ForkIdentity.DataRoot, ForkIdentity.TemporaryRoot);

        // The roots here are trusted caller inputs (synthetic roots in tests).
        public static void PrepareStorage(string dataRoot, string temporaryRoot)
        {
            var data = ArchivePathPolicy.GetRoot(dataRoot);
            var temp = ArchivePathPolicy.GetRoot(temporaryRoot);
            // Validate the entire known layout before the first creation.
            ArchivePathPolicy.CheckDirectoryChain(data);
            ArchivePathPolicy.CheckDirectoryChain(temp);
            foreach (var relative in DataDirectories)
                ArchivePathPolicy.CheckDirectoryChain(ArchivePathPolicy.Resolve(data, relative, true));
            foreach (var relative in TemporaryDirectories)
                ArchivePathPolicy.CheckDirectoryChain(ArchivePathPolicy.Resolve(temp, relative, true));
            foreach (var relative in KnownFiles)
                CheckOptionalRegularFile(ArchivePathPolicy.Resolve(data, relative, false));

            ArchivePathPolicy.CreateDirectory(data);
            ArchivePathPolicy.CreateDirectory(temp);
            foreach (var relative in DataDirectories)
                ArchivePathPolicy.CreateDirectory(ArchivePathPolicy.Resolve(data, relative, true));
            foreach (var relative in TemporaryDirectories)
                ArchivePathPolicy.CreateDirectory(ArchivePathPolicy.Resolve(temp, relative, true));
        }

        // Only copy a missing default. Existing content is preserved.
        public static void CopyMissingDefault(string source, string destinationFolder, string fileName)
        {
            var root = ArchivePathPolicy.GetRoot(destinationFolder);
            var target = ArchivePathPolicy.Resolve(root, fileName, false);
            if (!string.Equals(Path.GetDirectoryName(target), root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Default file must be a direct child.");
            ArchivePathPolicy.CheckDirectoryChain(root);
            if (CheckOptionalRegularFile(target))
                return;
            var sourcePath = ArchivePathPolicy.GetRoot(source);
            ArchivePathPolicy.CheckDirectoryChain(Path.GetDirectoryName(sourcePath));
            if (!CheckOptionalRegularFile(sourcePath))
                return;
            File.Copy(sourcePath, target, false);
        }

        private static bool CheckOptionalRegularFile(string path)
        {
            try
            {
                var attributes = File.GetAttributes(path);
                if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                    throw new InvalidDataException("Startup file is not a regular file.");
                return true;
            }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
        }
    }
}
