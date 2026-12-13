using System;
using System.Diagnostics;

namespace Lively.Core.Watchdog
{
    internal static class WallpaperProcessLifetime
    {
        // No window/IPC readiness wait before transferring the actual handle.
        // Never resolve a process from a PID or a name.
        internal static void Start(Process child, IWatchdogService watchdog, Action<Process> capture = null)
        {
            if (watchdog == null)
                throw new InvalidOperationException("Wallpaper watchdog is not configured.");

            watchdog.Start();
            if (!watchdog.IsRunning)
                throw new InvalidOperationException("Fork watchdog is unavailable.");

            if (!child.Start())
                throw new InvalidOperationException("Wallpaper process did not start.");

            try
            {
                if (!watchdog.Add(child))
                    throw new InvalidOperationException("Could not register the owned wallpaper process.");

                // Optional retained shutdown handle is captured before readiness.
                // If capture fails, the existing registration/cleanup failure path applies.
                capture?.Invoke(child);
            }
            catch (Exception registrationFailure)
            {
                try
                {
                    if (!child.HasExited)
                    {
                        child.Kill();
                        if (!child.WaitForExit(2000))
                            throw new TimeoutException("Owned wallpaper process did not stop.");
                    }
                }
                catch (Exception cleanupFailure)
                {
                    throw new AggregateException("Wallpaper registration and cleanup failed.",
                        registrationFailure, cleanupFailure);
                }
                throw;
            }
        }
    }
}
