using System;
using System.IO;
using System.Text;
using Lively.Common.Helpers.Archive;
using Newtonsoft.Json;

namespace Lively.Common.Helpers.Storage
{
    // Primary application documents must not silently become defaults
    // after a failed read. A successful load is required before saving.
    public sealed class ProtectedJsonStorage<T>
    {
        private readonly string path;
        private readonly string backupPath;
        private readonly object gate = new object();
        private byte[] loadedBytes;
        private readonly Func<T, byte[]> serialize;

        // Diagnostic for the last successful recovery, not a data payload.
        public string LastRecoveryMessage { get; private set; }

        public ProtectedJsonStorage(string path) : this(path, SerializeLegacy)
        {
        }

        // Only explicitly reviewed owners in this assembly may choose another
        // writer. Recovery, reading and save admission remain identical.
        internal ProtectedJsonStorage(string path, Func<T, byte[]> serialize)
        {
            this.path = Path.GetFullPath(path);
            backupPath = this.path + ".bak";
            this.serialize = serialize ?? throw new ArgumentNullException(nameof(serialize));
        }

        public T LoadOrCreate(Func<T> createDefault)
        {
            lock (gate)
            {
                loadedBytes = null;
                LastRecoveryMessage = null;
                try
                {
                    ArchivePathPolicy.CheckDirectoryChain(Path.GetDirectoryName(path));
                    T value;
                    byte[] bytes;
                    if (ExistsRegularFile(path))
                    {
                        bytes = File.ReadAllBytes(path);
                        try
                        {
                            value = ReadSnapshot(bytes);
                        }
                        catch (Exception error) when (IsDocumentError(error))
                        {
                            if (!ExistsRegularFile(backupPath))
                                throw;

                            // Read and validate the exact candidate before
                            // changing either the primary or its backup.
                            var recovered = File.ReadAllBytes(backupPath);
                            value = ReadSnapshot(recovered);

                            // Preserve the observed damaged bytes at a unique
                            // sibling path before attempting replacement.
                            var archive = path + ".corrupt-" + Guid.NewGuid().ToString("N");
                            Publish(archive, bytes, replaceExisting: false);
                            ArchivePathPolicy.CheckDirectoryChain(Path.GetDirectoryName(path));
                            if (!ExistsRegularFile(path) ||
                                !File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
                                throw new InvalidDataException("Application data changed during recovery; damaged snapshot retained at '" + archive + "'.");

                            Publish(path, recovered, replaceExisting: true);
                            bytes = recovered;
                            LastRecoveryMessage = $"Recovered application data '{path}' from '{backupPath}'. Damaged original retained at '{archive}'.";
                        }
                    }
                    else if (ExistsRegularFile(backupPath))
                    {
                        // Restore exactly the bytes we validated. Never replace
                        // a primary that appears during this recovery.
                        bytes = File.ReadAllBytes(backupPath);
                        value = ReadSnapshot(bytes);
                        Publish(path, bytes, replaceExisting: false);
                        LastRecoveryMessage = $"Recovered missing application data '{path}' from '{backupPath}'.";
                    }
                    else
                    {
                        value = createDefault();
                        if (value is null)
                            throw new InvalidDataException("Default storage document is null.");
                        bytes = serialize(value);
                        Publish(path, bytes, replaceExisting: false);
                    }
                    loadedBytes = bytes;
                    return value;
                }
                catch (Exception error)
                {
                    throw new InvalidDataException($"Cannot load application data at '{path}'. Existing data was not reset.", error);
                }
            }
        }

        // For consumers that do not own the document (e.g. Core reading
        // the UI-owned screensaver layout). Never publish, rotate, archive,
        // or change save admission from a read-only observation.
        public T ReadForUse(Func<T> whenMissing, out string recoveryMessage)
        {
            lock (gate)
            {
                recoveryMessage = null;
                ArchivePathPolicy.CheckDirectoryChain(Path.GetDirectoryName(path));
                if (ExistsRegularFile(path))
                {
                    var bytes = File.ReadAllBytes(path);
                    try { return ReadSnapshot(bytes); }
                    catch (Exception error) when (IsDocumentError(error))
                    {
                        if (!ExistsRegularFile(backupPath))
                            throw;
                    }
                }
                else if (!ExistsRegularFile(backupPath))
                    return whenMissing();

                var value = ReadSnapshot(File.ReadAllBytes(backupPath));
                recoveryMessage = $"Read application data from '{backupPath}' without changing '{path}'.";
                return value;
            }
        }

        public void Save(T value)
        {
            lock (gate)
            {
                if (loadedBytes is null)
                    throw new InvalidOperationException($"Saving is blocked until application data loads successfully: '{path}'.");
                if (value is null)
                    throw new ArgumentNullException(nameof(value));

                // Complete serialization before changing either file.
                var next = serialize(value);
                // Validate the exact serialized bytes using the established reader.
                ReadSnapshot(next);

                // Do not rotate an unreadable or externally changed primary
                // into the backup. Revoke save admission on a failed check.
                try
                {
                    ArchivePathPolicy.CheckDirectoryChain(Path.GetDirectoryName(path));
                    if (!ExistsRegularFile(path) ||
                        !File.ReadAllBytes(path).AsSpan().SequenceEqual(loadedBytes))
                        throw new InvalidDataException("Application data changed since it was loaded; reload before saving.");
                }
                catch
                {
                    loadedBytes = null;
                    throw;
                }

                // Back up the last validated bytes first. If backup publication
                // fails, do not publish the new primary. This is two atomic
                // file operations, not a multi-file atomic transaction.
                Publish(backupPath, loadedBytes, replaceExisting: true);
                try
                {
                    // Recheck after backup publication to narrow the race.
                    ArchivePathPolicy.CheckDirectoryChain(Path.GetDirectoryName(path));
                    if (!ExistsRegularFile(path) ||
                        !File.ReadAllBytes(path).AsSpan().SequenceEqual(loadedBytes))
                        throw new InvalidDataException("Application data changed during save; reload before saving.");
                    Publish(path, next, replaceExisting: true);
                    loadedBytes = next;
                }
                catch
                {
                    loadedBytes = null;
                    throw;
                }
            }
        }

        // IO/access failures must never be treated as corrupt JSON. Only
        // established reader failures, including its explicit null rejection.
        private static bool IsDocumentError(Exception error) =>
            error is JsonException ||
            error is ArgumentNullException argument && argument.ParamName == "json null/corrupt";

        private static T ReadSnapshot(byte[] bytes)
        {
            using var stream = new MemoryStream(bytes, writable: false);
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            return JsonStorage<T>.ReadData(reader);
        }

        private static byte[] SerializeLegacy(T value)
        {
            using var stream = new MemoryStream();
            JsonStorage<T>.WriteData(stream, value);
            return stream.ToArray();
        }

        private static void Publish(string target, byte[] bytes, bool replaceExisting) =>
            AtomicFileWriter.Write(target, stream => stream.Write(bytes, 0, bytes.Length), replaceExisting);

        private static bool ExistsRegularFile(string path)
        {
            FileAttributes attributes;
            try { attributes = File.GetAttributes(path); }
            catch (FileNotFoundException) { return false; }
            // A missing parent or inaccessible path is not a missing document.
            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new InvalidDataException("Application data path must be a regular file.");
            return true;
        }
    }
}
