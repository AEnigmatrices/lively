using Lively.Models;
using Lively.Models.Enums;
using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Common.Helpers.Archive
{
    // The caller supplies a trusted library root and a package-producing
    // callback. Production must require the default isolated library first.
    // The callback owns no existing library directory.
    public static class WallpaperMediaInstaller
    {
        public static async Task<string> InstallAsync(string libraryRoot,
            Func<string, Task<LivelyInfoModel>> populate, CancellationToken cancellation = default)
        {
            if (populate == null)
                throw new ArgumentNullException(nameof(populate));
            cancellation.ThrowIfCancellationRequested();
            var root = ArchivePathPolicy.GetRoot(libraryRoot);
            // Preserve the historical bulk-media destination and entry identity.
            var installed = Path.Combine(root, Constants.CommonPartialPaths.WallpaperInstallTempDir);
            var stagingParent = Path.Combine(root, "SaveData", "media-staging");
            ArchivePathPolicy.CheckDirectoryChain(installed);
            ArchivePathPolicy.CreateDirectory(stagingParent);

            var id = Guid.NewGuid().ToString("N");
            var stage = Path.Combine(stagingParent, id);
            var destination = Path.Combine(installed, id);
            ArchivePathPolicy.CheckDirectoryChain(stagingParent);
            if (!CreateDirectoryW(stage, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not allocate media staging directory.");

            try
            {
                cancellation.ThrowIfCancellationRequested();
                if (await populate(stage).ConfigureAwait(false) == null)
                    throw new InvalidDataException("Media import did not produce a package.");
                cancellation.ThrowIfCancellationRequested();
                ArchivePathPolicy.CheckDirectoryChain(stage);
                var metadata = WallpaperMetadataPolicy.Read(stage);
                if (metadata.Type != WallpaperType.picture && metadata.Type != WallpaperType.video &&
                    metadata.Type != WallpaperType.gif)
                    throw new InvalidDataException("Staged package is not local media.");
                WallpaperMetadataPolicy.ValidatePortable(stage, metadata, true);
                FlushAsset(stage, metadata.FileName);
                if (!string.IsNullOrEmpty(metadata.Thumbnail))
                    FlushAsset(stage, metadata.Thumbnail);
                if (!string.IsNullOrEmpty(metadata.Preview))
                    FlushAsset(stage, metadata.Preview);

                ArchivePathPolicy.CreateDirectory(installed);
                ArchivePathPolicy.CheckDirectoryChain(stage);
                ArchivePathPolicy.RequireMissing(destination);
                cancellation.ThrowIfCancellationRequested();
                Directory.Move(stage, destination);
                // No cancellation or UI work after committing publication.
                return destination;
            }
            catch (Exception original)
            {
                try { WallpaperArchiveInstaller.RemoveOwnedStage(stage); }
                catch (Exception cleanup)
                {
                    throw new AggregateException("Media staging failed and cleanup could not safely finish.", original, cleanup);
                }
                throw;
            }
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
