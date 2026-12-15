using System;
using System.IO;
using System.Text;
using Lively.Common.Helpers.Archive;

namespace Lively.Common.Helpers.Storage
{
    // Publish only complete, flushed files. This is a local filesystem
    // primitive, not a model lock, backup policy or power-loss guarantee.
    internal static class AtomicFileWriter
    {
        // Preserve File.WriteAllText's ordinary UTF-8/no-BOM text format.
        internal static void WriteText(string filePath, string text)
        {
            Write(filePath, stream =>
            {
                using var writer = new StreamWriter(stream, new UTF8Encoding(false), 1024, leaveOpen: true);
                writer.Write(text);
            });
        }

        internal static void Write(string filePath, Action<Stream> write, bool replaceExisting = true)
        {
            var target = Path.GetFullPath(filePath);
            var parent = Path.GetDirectoryName(target);
            if (string.IsNullOrEmpty(parent))
                throw new IOException("Storage target must be a file.");

            ArchivePathPolicy.CheckDirectoryChain(parent);
            if (replaceExisting)
                CheckTarget(target);
            else
                ArchivePathPolicy.RequireMissing(target);
            var temporary = Path.Combine(parent, Guid.NewGuid().ToString("N") + ".json-pending");
            bool owned = false;
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    owned = true;
                    write(stream);
                    stream.Flush(flushToDisk: true);
                }

                ArchivePathPolicy.CheckDirectoryChain(parent);
                var attributes = File.GetAttributes(temporary);
                if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                    throw new InvalidDataException("Storage staging file is not a regular file.");

                // Never delete the target, truncate it, or fall back to copy.
                // A simultaneous first publication may fail rather than
                // overwrite a destination that appeared after inspection.
                if (replaceExisting && CheckTarget(target))
                    File.Replace(temporary, target, null);
                else
                    File.Move(temporary, target);
                owned = false;
            }
            catch (Exception original)
            {
                if (owned)
                {
                    try
                    {
                        ArchivePathPolicy.CheckDirectoryChain(parent);
                        // Delete only this invocation's staging name, never
                        // sweep other pending files or follow a redirected path.
                        if (File.Exists(temporary))
                        {
                            var attributes = File.GetAttributes(temporary);
                            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                                throw new InvalidDataException("Storage staging path was redirected.");
                            File.Delete(temporary);
                        }
                    }
                    catch (Exception cleanup)
                    {
                        throw new AggregateException("Storage write failed and staging cleanup could not safely finish.", original, cleanup);
                    }
                }
                throw;
            }
        }

        private static bool CheckTarget(string target)
        {
            FileAttributes attributes;
            try { attributes = File.GetAttributes(target); }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }

            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new InvalidDataException("Storage target must be a regular file.");
            if ((attributes & FileAttributes.ReadOnly) != 0)
                throw new UnauthorizedAccessException("Storage target is read-only.");
            return true;
        }
    }
}
