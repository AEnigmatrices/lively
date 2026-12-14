using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading.Tasks;

namespace Lively.Core
{
    internal static class WallpaperRemoval
    {
        // The process-backed implementations use retained-handle waits and do
        // not require a WPF dispatcher for Dispose/Close. Other implementations
        // may own WPF objects: preserve their original caller/dispatcher path.
        // Never mutate the active collection on this worker.
        internal static async Task RunAsync(bool processBacked, Action remove)
        {
            if (processBacked)
                await Task.Run(remove);
            else
                remove();
        }

        // The caller owns the mutation gate. Retire all targets before any
        // awaited shutdown; remove only confirmed successful disposals.
        internal static async Task RemoveActiveAsync<T>(List<T> active, IReadOnlyList<T> targets,
            Action<T> retire, Func<T, Task> remove)
        {
            var errors = new List<Exception>();
            var retired = new List<T>();
            foreach (var item in targets)
            {
                try { retire(item); retired.Add(item); }
                catch (Exception error) { errors.Add(error); }
            }

            foreach (var item in retired)
            {
                try
                {
                    await remove(item);
                    active.Remove(item);
                }
                catch (Exception error) { errors.Add(error); }
            }
            ThrowFailures(errors);
        }

        internal static void ThrowFailures(List<Exception> errors)
        {
            if (errors.Count == 1)
                ExceptionDispatchInfo.Capture(errors[0]).Throw();
            if (errors.Count > 1)
                throw new AggregateException("Wallpaper removal failed.", errors);
        }
    }
}
