using System;
using System.IO;
using Lively.Common.Helpers.Archive;

namespace Lively.Common.Helpers.Storage
{
    // Primary application documents must not silently become defaults
    // after a failed read. A successful load is required before saving.
    public sealed class ProtectedJsonStorage<T>
    {
        private readonly string path;
        private readonly object gate = new object();
        private bool loaded;

        public ProtectedJsonStorage(string path)
        {
            this.path = Path.GetFullPath(path);
        }

        public T LoadOrCreate(Func<T> createDefault)
        {
            lock (gate)
            {
                loaded = false;
                try
                {
                    ArchivePathPolicy.CheckDirectoryChain(Path.GetDirectoryName(path));
                    T value;
                    if (ExistsRegularFile())
                        value = JsonStorage<T>.LoadData(path);
                    else
                    {
                        value = createDefault();
                        if (value is null)
                            throw new InvalidDataException("Default storage document is null.");
                        JsonStorage<T>.StoreData(path, value, replaceExisting: false);
                    }
                    loaded = true;
                    return value;
                }
                catch (Exception error)
                {
                    throw new InvalidDataException($"Cannot load application data at '{path}'. Existing data was not reset.", error);
                }
            }
        }

        public void Save(T value)
        {
            lock (gate)
            {
                if (!loaded)
                    throw new InvalidOperationException($"Saving is blocked until application data loads successfully: '{path}'.");
                if (value is null)
                    throw new ArgumentNullException(nameof(value));
                JsonStorage<T>.StoreData(path, value);
            }
        }

        private bool ExistsRegularFile()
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
