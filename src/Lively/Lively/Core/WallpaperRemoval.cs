using System;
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
    }
}
