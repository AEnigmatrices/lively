using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Common.Helpers.Archive
{
    // One exclusive workspace per conversion. Consumers that hand a path to
    // another process must retain it, since RPC failure is not proof that
    // the other process no longer needs the file.
    public static class MediaConversionWorkspace
    {
        public static async Task<T> RunAsync<T>(string temporaryRoot, string sourceFile, string extension,
            Func<string, string, Task<bool>> convert, Func<string, Task<T>> consume,
            bool retainAfterHandoff, Action<Exception> cleanupError, CancellationToken cancellation = default)
            where T : class
        {
            if (convert == null) throw new ArgumentNullException(nameof(convert));
            if (consume == null) throw new ArgumentNullException(nameof(consume));
            if (cleanupError == null) throw new ArgumentNullException(nameof(cleanupError));
            cancellation.ThrowIfCancellationRequested();
            if (!string.Equals(extension, ".webm", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Unsupported media conversion output extension.");

            var source = WallpaperMetadataPolicy.ResolveExternalFile(sourceFile);
            var root = ArchivePathPolicy.GetRoot(temporaryRoot);
            var parent = Path.Combine(root, "media-conversion");
            ArchivePathPolicy.CreateDirectory(parent);
            var workspace = Path.Combine(parent, Guid.NewGuid().ToString("N"));
            // Preserve the original basename for package title generation.
            var leaf = Path.GetFileNameWithoutExtension(source) + extension;
            var output = ArchivePathPolicy.Resolve(workspace, leaf, false);
            ArchivePathPolicy.CheckDirectoryChain(parent);
            if (!CreateDirectoryW(workspace, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not allocate media conversion workspace.");

            bool handedOff = false;
            try
            {
                cancellation.ThrowIfCancellationRequested();
                ArchivePathPolicy.CheckDirectoryChain(workspace);
                ArchivePathPolicy.RequireMissing(output);
                var converted = await convert(source, output);
                cancellation.ThrowIfCancellationRequested();
                if (!converted)
                    return null;

                WallpaperMetadataPolicy.ResolveLocalFile(workspace, leaf, true);
                using (var stream = new FileStream(output, FileMode.Open, FileAccess.Write, FileShare.None))
                {
                    if (stream.Length == 0 || stream.Length > ArchiveExtractionLimits.Default.MaxEntryBytes)
                        throw new InvalidDataException("Converted media is empty or exceeds copy policy.");
                    stream.Flush(flushToDisk: true);
                }
                cancellation.ThrowIfCancellationRequested();
                handedOff = true;
                return await consume(output);
            }
            finally
            {
                if (!handedOff || !retainAfterHandoff)
                {
                    try { WallpaperArchiveInstaller.RemoveOwnedStage(workspace); }
                    catch (Exception error)
                    {
                        // Do not mask consumer failure or report an already
                        // committed import as failed because cleanup failed.
                        try { cleanupError(error); }
                        catch (Exception) { }
                    }
                }
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CreateDirectoryW(string lpPathName, IntPtr lpSecurityAttributes);
    }
}
