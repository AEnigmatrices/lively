using System;
using System.Threading;
using System.Threading.Tasks;
using Lively.Models;

namespace Lively.Grpc.Client
{
    // The view models still edit a shared draft. Coordinate its transport,
    // not its individual properties. An unacknowledged write requires reload.
    internal sealed class SettingsDraftClientState
    {
        private readonly SettingsRpcSequence sequence;
        private SettingsModel current;
        private bool requiresReload = true; // accessed only under sequence

        internal SettingsDraftClientState(TimeSpan budget) =>
            sequence = new SettingsRpcSequence(budget);

        internal SettingsModel Current => Volatile.Read(ref current);

        internal Task ReloadAsync(Func<TimeSpan, Task<SettingsModel>> read) =>
            sequence.RunAsync(async budget =>
            {
                requiresReload = true;
                var loaded = await read(budget).ConfigureAwait(false);
                if (loaded == null)
                    throw new InvalidOperationException("Settings reload returned no document.");
                // A new identity distinguishes this draft from queued saves
                // captured before the reload, even if values are unchanged.
                Volatile.Write(ref current, loaded.CopyForUpdate());
                requiresReload = false;
            });

        internal async Task SaveAsync<TRequest>(Func<SettingsModel, TRequest> capture,
            Func<TRequest, TimeSpan, Task> save)
        {
            var draft = Current ?? throw new InvalidOperationException("Settings have not loaded.");
            var request = capture(draft);
            await sequence.RunAsync(async budget =>
            {
                if (requiresReload)
                    throw new InvalidOperationException("Settings must be reloaded before another save.");
                if (!ReferenceEquals(draft, Current))
                    throw new InvalidOperationException("Settings draft was replaced before save; review the reloaded settings.");
                try { await save(request, budget).ConfigureAwait(false); }
                catch { requiresReload = true; throw; }
            }).ConfigureAwait(false);
        }
    }
}
