using System;
using System.IO;
using Lively.Models;

namespace Lively.Utility.Screensaver
{
    // Kept dependency-free so the legacy launcher and contract tests can use
    // exactly the same validation code.
    internal static class ForkLaunchPath
    {
        internal static bool TryResolve(string registeredRoot, string expectedRoot, out string executable)
        {
            executable = null;
            try
            {
                if (string.IsNullOrWhiteSpace(registeredRoot) || string.IsNullOrWhiteSpace(expectedRoot))
                    return false;

                // Reject relative, UNC, device and drive-relative paths.
                if (!IsDriveAbsolute(registeredRoot) || !IsDriveAbsolute(expectedRoot))
                    return false;

                var root = Path.GetFullPath(registeredRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var expected = Path.GetFullPath(expectedRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (!string.Equals(root, expected, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(Path.GetFileName(expected), ForkIdentity.Prefix, StringComparison.OrdinalIgnoreCase))
                    return false;

                // Reject existing reparse points in the entire directory chain,
                // including the executable itself. This is a conservative check,
                // not an authentication or race-free trust guarantee.
                for (var dir = new DirectoryInfo(root); dir != null; dir = dir.Parent)
                {
                    if (!dir.Exists || (dir.Attributes & FileAttributes.ReparsePoint) != 0)
                        return false;
                }

                var candidate = Path.Combine(root, ForkIdentity.CoreExecutableName);
                if (!File.Exists(candidate) || (File.GetAttributes(candidate) & FileAttributes.ReparsePoint) != 0)
                    return false;

                executable = candidate;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsDriveAbsolute(string path) =>
            path.Length >= 3 && ((path[0] >= 'A' && path[0] <= 'Z') ||
                (path[0] >= 'a' && path[0] <= 'z')) &&
            path[1] == ':' && (path[2] == '\\' || path[2] == '/');
    }
}
