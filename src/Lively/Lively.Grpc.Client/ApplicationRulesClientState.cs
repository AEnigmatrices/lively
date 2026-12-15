using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Lively.Models;

namespace Lively.Grpc.Client
{
    // Only this owner publishes confirmed application-rule snapshots.
    // UI edits are short, synchronous model operations, not UI callbacks.
    internal sealed class ApplicationRulesClientState
    {
        private readonly SettingsRpcSequence sequence;
        private List<ApplicationRulesModel> current = new List<ApplicationRulesModel>();
        // Accessed only inside the document sequence.
        private bool requiresReload = true;

        internal ApplicationRulesClientState(TimeSpan budget) =>
            sequence = new SettingsRpcSequence(budget);

        internal List<ApplicationRulesModel> GetSnapshot() => Clone(Volatile.Read(ref current));

        internal Task ReloadAsync(Func<TimeSpan, Task<List<ApplicationRulesModel>>> read) =>
            sequence.RunAsync(async budget =>
            {
                requiresReload = true;
                var loaded = await read(budget).ConfigureAwait(false);
                Volatile.Write(ref current, Clone(loaded));
                requiresReload = false;
            });

        internal Task SaveAsync(Func<List<ApplicationRulesModel>, TimeSpan, Task> save) =>
            sequence.RunAsync(async budget =>
            {
                RequireLoaded();
                try { await save(GetSnapshot(), budget).ConfigureAwait(false); }
                catch { requiresReload = true; throw; }
            });

        internal async Task<List<ApplicationRulesModel>> EditAsync(
            Func<List<ApplicationRulesModel>, bool> edit,
            Func<List<ApplicationRulesModel>, TimeSpan, Task> save)
        {
            List<ApplicationRulesModel> result = null;
            await sequence.RunAsync(async budget =>
            {
                RequireLoaded();
                var candidate = GetSnapshot();
                if (edit(candidate))
                {
                    // Separate callback-owned models, transport input and
                    // the published state, including individual rule objects.
                    var next = Clone(candidate);
                    try { await save(Clone(next), budget).ConfigureAwait(false); }
                    catch { requiresReload = true; throw; }
                    Volatile.Write(ref current, next);
                }
                result = GetSnapshot();
            }).ConfigureAwait(false);
            return result;
        }

        private void RequireLoaded()
        {
            if (requiresReload)
                throw new InvalidOperationException("Application rules must be reloaded before another save.");
        }

        private static List<ApplicationRulesModel> Clone(IEnumerable<ApplicationRulesModel> rules) =>
            rules.Select(x => new ApplicationRulesModel(x.AppName, x.Rule)).ToList();
    }
}
