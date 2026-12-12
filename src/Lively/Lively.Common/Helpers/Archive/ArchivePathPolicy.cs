using System;
using System.IO;

namespace Lively.Common.Helpers.Archive
{
    internal static class ArchivePathPolicy
    {
        private static readonly char[] Separators = { '/', '\\' };
        private const string InvalidWindowsChars = "<>:\"|?*";

        internal static string GetRoot(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || path.Length < 3 ||
                !((path[0] >= 'A' && path[0] <= 'Z') || (path[0] >= 'a' && path[0] <= 'z')) ||
                path[1] != ':' || (path[2] != '\\' && path[2] != '/'))
                throw new InvalidDataException("Archive destination must be a local absolute drive path.");
            var root = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (root.Length <= 2)
                throw new InvalidDataException("Archive destination must not be a drive root.");
            return root;
        }

        internal static string Resolve(string root, string entryName, bool directory)
        {
            if (string.IsNullOrEmpty(entryName))
                throw new InvalidDataException("Empty archive entry name.");
            if (directory && (entryName.EndsWith("/") || entryName.EndsWith("\\")))
                entryName = entryName.Substring(0, entryName.Length - 1);
            var segments = entryName.Split(Separators, StringSplitOptions.None);
            foreach (var segment in segments)
                CheckSegment(segment);

            var result = Path.GetFullPath(Path.Combine(root, string.Join(Path.DirectorySeparatorChar.ToString(), segments)));
            if (!result.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Archive entry is outside its destination.");
            return result;
        }

        private static void CheckSegment(string segment)
        {
            if (segment.Length == 0 || segment == "." || segment == ".." ||
                segment.EndsWith(".") || segment.EndsWith(" "))
                throw new InvalidDataException("Ambiguous archive path segment.");
            foreach (var ch in segment)
                if (ch < 32 || InvalidWindowsChars.IndexOf(ch) >= 0)
                    throw new InvalidDataException("Invalid archive path character.");

            // DOS device names also remain reserved with an extension.
            var stem = segment.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
            if (stem == "CON" || stem == "PRN" || stem == "AUX" || stem == "NUL" ||
                stem == "CONIN$" || stem == "CONOUT$" ||
                (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) ||
                 stem.StartsWith("LPT", StringComparison.Ordinal)) &&
                 "123456789\u00b9\u00b2\u00b3".IndexOf(stem[3]) >= 0))
                throw new InvalidDataException("Reserved archive path name.");
        }

        internal static void CheckEntryAttributes(int attributes, bool directory)
        {
            if (attributes == -1)
                return; // ZIP entry does not supply attributes.
            if ((attributes & (int)FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Reparse-point archive entry.");
            int unixType = (attributes >> 16) & 0xf000;
            if (unixType != 0 && unixType != (directory ? 0x4000 : 0x8000))
                throw new InvalidDataException("Non-regular archive entry.");
        }

        // Inspect from the drive root down. Missing components are allowed
        // during preflight, but other attribute failures propagate.
        internal static void CheckDirectoryChain(string path)
        {
            var info = new DirectoryInfo(path);
            if (info.Parent != null)
                CheckDirectoryChain(info.Parent.FullName);
            var attributes = TryGetAttributes(info.FullName);
            if (attributes.HasValue &&
                ((attributes.Value & FileAttributes.Directory) == 0 ||
                 (attributes.Value & FileAttributes.ReparsePoint) != 0))
                throw new InvalidDataException("Archive destination contains a non-directory or reparse point.");
        }

        internal static void CreateDirectory(string path)
        {
            CheckDirectoryChain(path);
            Directory.CreateDirectory(path);
            CheckDirectoryChain(path);
        }

        internal static void RequireMissing(string path)
        {
            if (TryGetAttributes(path).HasValue)
                throw new InvalidDataException("Archive extraction refuses to overwrite an existing path.");
        }

        private static FileAttributes? TryGetAttributes(string path)
        {
            try { return File.GetAttributes(path); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }
    }
}
