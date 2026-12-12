using System;
using System.IO;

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

        public static string DataRoot => BuildRoot(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        public static string TemporaryRoot => BuildRoot(Path.GetTempPath());
        public static string DefaultLibraryDirectory => Path.Combine(DataRoot, "Library");

        private static string BuildRoot(string parent)
        {
            if (string.IsNullOrWhiteSpace(parent) || !Path.IsPathRooted(parent))
                throw new InvalidOperationException("Cannot determine the fork storage root.");
            return Path.Combine(parent, Prefix);
        }
    }
}
