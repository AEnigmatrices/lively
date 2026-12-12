using System;
using System.IO;
using System.Globalization;

namespace Lively.Models
{
    /// <summary>
    /// Stable internal fork identity, independent of display branding.
    /// Keep this layer free of Common and platform-specific dependencies.
    /// </summary>
    public static class ForkIdentity
    {
        public const string Prefix = "AEnigmatrices.Lively";
        public const string StartupRegistryValue = Prefix;
        public const string TokenStoreEntropy = Prefix + ".TokenStore.v1";
        public const bool StartupDefault = false;
        public const string InstallerAppId = "{85D402CC-822C-5AE3-8720-743496EC35FD}";
        public const string CoreExecutableName = Prefix + ".Core.exe";
        public const string ScreensaverExecutableName = Prefix + ".Screensaver.exe";
        public const string WatchdogExecutableName = Prefix + ".Watchdog.exe";
        public const string UiExecutableName = Prefix + ".UI.exe";
        public const string CliExecutableName = Prefix + ".Cli.exe";
        public const string ConsoleDemoExecutableName = Prefix + ".ConsoleDemo.exe";
        public const string CefExecutableName = Prefix + ".Player.CefSharp.exe";
        public const string WebView2ExecutableName = Prefix + ".Player.WebView2.exe";
        public const string WmfExecutableName = Prefix + ".Player.Wmf.exe";
        public const string LibVlcExecutableName = Prefix + ".Player.Vlc.exe";
        public const string InstallerRegistryPath =
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\" + InstallerAppId + "_is1";
        public const string CoreMutex = @"Local\" + Prefix + ".Core";
        public const string GrpcPipePrefix = Prefix + ".Grpc";
        public const string DataWriterMutexPrefix = @"Global\" + Prefix + ".DataWriter";

        public static string DataRoot => BuildRoot(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        public static string TemporaryRoot => BuildRoot(Path.GetTempPath());
        public static string DefaultLibraryDirectory => Path.Combine(DataRoot, "Library");
        public static string UserInstallationRoot => Path.Combine(DataRootParent(), "Programs", Prefix);
        private static string DataRootParent() => Path.GetDirectoryName(DataRoot);

        // Shared by Core startup and the legacy screensaver. These checks
        // validate path shape and current attributes, not binary authenticity.
        public static bool TryResolveInstalledCore(string registeredRoot, string expectedRoot, out string executable)
        {
            executable = null;
            try
            {
                if (!IsDriveAbsolute(registeredRoot) || !IsDriveAbsolute(expectedRoot))
                    return false;
                var root = Path.GetFullPath(registeredRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var expected = Path.GetFullPath(expectedRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (!string.Equals(root, expected, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(Path.GetFileName(expected), Prefix, StringComparison.OrdinalIgnoreCase))
                    return false;
                for (var dir = new DirectoryInfo(root); dir != null; dir = dir.Parent)
                {
                    if (!dir.Exists || (dir.Attributes & FileAttributes.ReparsePoint) != 0)
                        return false;
                }

                var candidate = Path.Combine(root, CoreExecutableName);
                var attributes = File.GetAttributes(candidate);
                if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                    return false;
                executable = candidate;
                return true;
            }
            catch { return false; }
        }

        public static bool TryGetStartupCommand(string processPath, string expectedRoot, out string command)
        {
            command = null;
            try
            {
                if (!IsDriveAbsolute(processPath) ||
                    !TryResolveInstalledCore(expectedRoot, expectedRoot, out var executable) ||
                    !string.Equals(Path.GetFullPath(processPath), executable, StringComparison.OrdinalIgnoreCase))
                    return false;
                command = "\"" + executable + "\"";
                return true;
            }
            catch { return false; }
        }

        private static bool IsDriveAbsolute(string path) =>
            !string.IsNullOrEmpty(path) && path.Length >= 3 &&
            ((path[0] >= 'A' && path[0] <= 'Z') || (path[0] >= 'a' && path[0] <= 'z')) &&
            path[1] == ':' && (path[2] == '\\' || path[2] == '/');

        public static string GetGrpcPipeName(string userSid, int sessionId)
        {
            ValidateSid(userSid);
            if (sessionId < 0)
                throw new ArgumentOutOfRangeException(nameof(sessionId));
            return GrpcPipePrefix + "." + userSid + "." + sessionId.ToString(CultureInfo.InvariantCulture);
        }

        public static string GetDataWriterMutexName(string userSid)
        {
            ValidateSid(userSid);
            return DataWriterMutexPrefix + "." + userSid;
        }

        private static void ValidateSid(string userSid)
        {
            // Names must be derived from a canonical Windows SID, not a username
            // or an arbitrary delimiter-bearing string.
            if (string.IsNullOrEmpty(userSid) || !userSid.StartsWith("S-", StringComparison.Ordinal))
                throw new ArgumentException("A Windows SID is required.", nameof(userSid));
            var parts = userSid.Split('-');
            if (parts.Length < 4)
                throw new ArgumentException("A Windows SID is required.", nameof(userSid));
            for (var i = 1; i < parts.Length; i++)
            {
                if (parts[i].Length == 0)
                    throw new ArgumentException("A Windows SID is required.", nameof(userSid));
                foreach (var c in parts[i])
                    if (c < '0' || c > '9')
                        throw new ArgumentException("A Windows SID is required.", nameof(userSid));
            }
        }

        private static string BuildRoot(string parent)
        {
            if (string.IsNullOrWhiteSpace(parent) || !Path.IsPathRooted(parent))
                throw new InvalidOperationException("Cannot determine the fork storage root.");
            return Path.Combine(parent, Prefix);
        }
    }
}
