#nullable enable
using Microsoft.Win32.SafeHandles;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace Lively.Core.Watchdog
{
    internal enum OwnedShutdownOutcome
    {
        AlreadyExited,
        GracefulExit,
        ForcedExit
    }

    // Owns a duplicate of the actual launched process handle, independent of Process disposal.
    // The optional close request is delivered on a separate worker within the grace period.
    // Never remove watchdog registration or release this handle before exit has been confirmed.
    internal sealed class OwnedProcessShutdown : IDisposable
    {
        internal const int GraceMilliseconds = 3000;
        internal const int ForceWaitMilliseconds = 2000;
        private readonly object gate = new();
        private readonly Func<int, bool> waitForExit;
        private readonly Action terminate;
        private readonly Action release;
        private Task<OwnedShutdownOutcome>? attempt;
        private bool disposed;

        internal OwnedProcessShutdown(Func<int, bool> waitForExit, Action terminate, Action release)
        {
            this.waitForExit = waitForExit;
            this.terminate = terminate;
            this.release = release;
        }

        internal static OwnedProcessShutdown Capture(Process launched)
        {
            using var current = Process.GetCurrentProcess();
            var retained = new SafeProcessHandle(WatchdogHandleTransfer.DuplicateFor(launched, current, true), true);

            bool Wait(int milliseconds)
            {
                var result = WaitForSingleObject(retained, (uint)milliseconds);
                return result switch
                {
                    0 => true,
                    258 => false,
                    _ => throw new Win32Exception(Marshal.GetLastWin32Error())
                };
            }

            void Terminate()
            {
                if (!TerminateProcess(retained, 1))
                {
                    var error = Marshal.GetLastWin32Error();
                    // Process may have exited between the zero-time check and termination.
                    if (!Wait(0))
                        throw new Win32Exception(error);
                }
            }

            return new OwnedProcessShutdown(Wait, Terminate, retained.Dispose);
        }

        // Concurrent callers share one attempt. Success is retained; a failed attempt can be retried.
        // No cancellation of cleanup: caller cancellation must not abandon an owned live child.
        internal Task<OwnedShutdownOutcome> StopAsync(int graceMilliseconds = GraceMilliseconds,
            int forceWaitMilliseconds = ForceWaitMilliseconds, Action? requestClose = null,
            Action<Exception>? reportCloseFailure = null)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(graceMilliseconds);
            ArgumentOutOfRangeException.ThrowIfNegative(forceWaitMilliseconds);
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(disposed, this);
                if (attempt != null && (!attempt.IsCompleted || attempt.IsCompletedSuccessfully))
                    return attempt;

                return attempt = Task.Run(() =>
                {
                    if (waitForExit(0))
                        return OwnedShutdownOutcome.AlreadyExited;
                    if (graceMilliseconds > 0)
                    {
                        if (requestClose != null)
                        {
                            // Never await a pipe write: a blocked renderer must still reach escalation.
                            // Its worker observes delivery errors even if exit wins the race.
                            _ = Task.Run(() =>
                            {
                                try { requestClose(); }
                                catch (Exception error) { reportCloseFailure?.Invoke(error); }
                            });
                        }

                        if (waitForExit(graceMilliseconds))
                            return OwnedShutdownOutcome.GracefulExit;
                    }

                    terminate();
                    if (!waitForExit(forceWaitMilliseconds))
                        throw new TimeoutException("Owned wallpaper process did not exit after termination.");
                    return OwnedShutdownOutcome.ForcedExit;
                });
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (disposed)
                    return;
                if (attempt != null && !attempt.IsCompleted)
                    throw new InvalidOperationException("Cannot dispose an active shutdown attempt.");
                disposed = true;
                release();
            }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool TerminateProcess(SafeProcessHandle handle, uint exitCode);
    }
}
