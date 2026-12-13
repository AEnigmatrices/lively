using System;
using System.Diagnostics;
using System.Threading;

namespace Lively.Core.Watchdog
{
    // Reject a second ShowAsync on the same wallpaper without stopping its first launch.
    internal sealed class WallpaperLaunchGuard
    {
        private int claimed;

        internal void Claim()
        {
            if (Interlocked.Exchange(ref claimed, 1) != 0)
                throw new InvalidOperationException("Wallpaper instance has already attempted startup.");
        }
    }

    // Both the native Process.Exited event and a successful retained-handle wait
    // can observe the same exit. Claim before reading ExitCode, which can reenter.
    internal sealed class WallpaperExitGuard
    {
        private int claimed;
        internal bool TryClaim() => Interlocked.Exchange(ref claimed, 1) == 0;
    }

    // Lazily owns a cancellation source for one native startup operation.
    // Dispose only when the consumer has finished, never while it is awaiting.
    internal sealed class WallpaperStartupCancellation
    {
        private readonly object gate = new();
        private CancellationTokenSource source;
        private bool stopped;
        private bool completed;

        internal CancellationToken Begin()
        {
            lock (gate)
            {
                if (completed || source != null)
                    throw new InvalidOperationException("Startup cancellation already used.");
                if (stopped)
                    throw new OperationCanceledException("Wallpaper startup was stopped.");
                source = new CancellationTokenSource();
                return source.Token;
            }
        }

        internal void Cancel()
        {
            lock (gate)
            {
                stopped = true;
                source?.Cancel();
            }
        }

        internal void Complete()
        {
            lock (gate)
            {
                completed = true;
                source?.Dispose();
                source = null;
            }
        }
    }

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

            bool captureAttempted = false;
            try
            {
                if (!watchdog.Add(child))
                    throw new InvalidOperationException("Could not register the owned wallpaper process.");

                // Optional retained shutdown handle is captured before readiness.
                // If capture fails, the existing registration/cleanup failure path applies.
                captureAttempted = true;
                capture?.Invoke(child);
            }
            catch (Exception registrationFailure)
            {
                // If registration rejected the child before capture, retain its actual
                // handle for the caller's retry path before attempting immediate cleanup.
                // A capture failure must not prevent the original cleanup attempt.
                Exception captureFailure = null;
                if (!captureAttempted && capture != null)
                {
                    try { capture(child); }
                    catch (Exception error) { captureFailure = error; }
                }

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
                    if (captureFailure != null)
                        throw new AggregateException("Wallpaper registration, capture and cleanup failed.",
                            registrationFailure, captureFailure, cleanupFailure);
                    throw new AggregateException("Wallpaper registration and cleanup failed.",
                        registrationFailure, cleanupFailure);
                }
                if (captureFailure != null)
                    throw new AggregateException("Wallpaper registration and capture failed.",
                        registrationFailure, captureFailure);
                throw;
            }
        }

        // Caller serializes against Start and exit cleanup. Id reads association only;
        // no process is reopened by PID. Associated children remain on the exit path.
        internal static bool DisposeIfUnstarted(Process child, Action detachHandlers)
        {
            try
            {
                _ = child.Id;
                return false;
            }
            catch (InvalidOperationException)
            {
                detachHandlers();
                child.Dispose();
                return true;
            }
        }
    }
}
