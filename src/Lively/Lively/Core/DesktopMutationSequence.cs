using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Core
{
    internal static class DesktopMutationSequence
    {
        // Do not change synchronization context: the desktop caller may own a dispatcher.
        // Operations called from inside this boundary must not reacquire the gate.
        internal static async Task RunAsync(SemaphoreSlim gate, Func<Task> operation)
        {
            await gate.WaitAsync();
            try
            {
                await operation();
            }
            finally
            {
                gate.Release();
            }
        }

        // Re-evaluate event relevance after entering the gate, not before
        // waiting behind a competing mutation. Exceptions still release it.
        internal static Task RunIfAsync(SemaphoreSlim gate, Func<bool> shouldRun, Func<Task> operation)
        {
            return RunAsync(gate, () => shouldRun() ? operation() : Task.CompletedTask);
        }

        // One restore intent per display. Caller serializes mutations and uses
        // the established display identity comparison rather than object identity.
        internal static void RememberPending<T>(List<T> pending, T item, Func<T, T, bool> sameTarget)
        {
            pending.RemoveAll(existing => sameTarget(existing, item));
            pending.Add(item);
        }

        // Snapshot before awaits: successful loads can also supersede restore
        // intents. Keep missing-display and failed-attachment entries for retry.
        internal static async Task RestorePendingAsync<T>(List<T> pending, Func<T, Task<bool>> restore)
        {
            foreach (var item in pending.ToArray())
            {
                if (!pending.Contains(item))
                    continue;
                if (await restore(item))
                    pending.Remove(item);
            }
        }

        // Use the captured layout. Duplicate mode creates the entire arrangement
        // in its first load operation; per-display mode restores each snapshot item.
        internal static async Task RestoreAsync<T>(IEnumerable<T> snapshot, bool duplicate,
            Func<T, Task> restore)
        {
            foreach (var item in snapshot)
            {
                await restore(item);
                if (duplicate)
                    break;
            }
        }
    }
}
