using System;
using Lively.Models;

namespace Lively.Common.Helpers.Storage
{
    // Transitional owner for settings document replacement. Monitor objects
    // remain owned by the display manager; legacy readers see the current
    // model reference, not a fully immutable deep snapshot.
    public sealed class SettingsDocumentStore
    {
        private readonly object gate = new object();
        private readonly ProtectedJsonStorage<SettingsModel> storage;
        private SettingsModel current;

        public SettingsDocumentStore(string path) => storage = new(path);

        public SettingsModel Current
        {
            get
            {
                lock (gate)
                    return RequireCurrent();
            }
        }

        public string Reload()
        {
            lock (gate)
            {
                current = storage.LoadOrCreate(() => new SettingsModel());
                return storage.LastRecoveryMessage;
            }
        }

        public (SettingsModel Before, SettingsModel After) Update(Action<SettingsModel> change)
        {
            lock (gate)
            {
                var before = RequireCurrent();
                var candidate = before.CopyForUpdate();
                change(candidate);
                storage.Save(candidate);
                current = candidate;
                return (before, candidate);
            }
        }

        // Retained for startup and legacy callers during migration.
        public void SaveCurrent()
        {
            lock (gate)
                storage.Save(RequireCurrent());
        }

        private SettingsModel RequireCurrent() =>
            current ?? throw new InvalidOperationException("Settings have not loaded.");
    }
}
