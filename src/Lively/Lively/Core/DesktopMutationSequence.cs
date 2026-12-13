using System;
using System.Collections.Generic;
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
