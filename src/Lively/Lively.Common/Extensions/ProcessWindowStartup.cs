#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Common.Extensions
{
    // One elapsed-time budget covers input idle, window search and optional startup dialog.
    // Native callbacks must themselves be bounded. Zero means no usable window before exit/deadline.
    internal static class ProcessWindowStartup
    {
        internal static async Task<IntPtr> WaitAsync(int timeoutMilliseconds, Func<bool> hasExited,
            Func<int, bool> waitForIdle, Func<IntPtr> findWindow, Func<IntPtr, int, bool>? advanceDialog,
            CancellationToken cancellationToken, TimeProvider? clock = null,
            Func<int, CancellationToken, Task>? delay = null)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(timeoutMilliseconds);
            clock ??= TimeProvider.System;
            delay ??= (milliseconds, token) => Task.Delay(milliseconds, token);
            var started = clock.GetTimestamp();

            int Remaining()
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (hasExited())
                    return 0;
                var elapsed = clock.GetElapsedTime(started).TotalMilliseconds;
                return (int)Math.Max(0, timeoutMilliseconds - Math.Ceiling(elapsed));
            }

            int remaining;
            while ((remaining = Remaining()) > 0)
            {
                if (waitForIdle(Math.Min(remaining, 50)))
                    break;
                remaining = Remaining();
                if (remaining > 0)
                    await delay(Math.Min(remaining, 10), cancellationToken).ConfigureAwait(false);
            }

            var dialogChecked = false;
            while ((remaining = Remaining()) > 0)
            {
                var window = findWindow();
                remaining = Remaining();
                if (remaining == 0)
                    return IntPtr.Zero;

                if (window != IntPtr.Zero)
                {
                    if (dialogChecked || advanceDialog == null)
                        return window;

                    dialogChecked = true;
                    var needsNewSearch = advanceDialog(window, remaining);
                    remaining = Remaining();
                    if (remaining == 0)
                        return IntPtr.Zero;
                    if (!needsNewSearch)
                        return window;
                }

                await delay(Math.Min(remaining, 10), cancellationToken).ConfigureAwait(false);
            }

            return IntPtr.Zero;
        }
    }
}
