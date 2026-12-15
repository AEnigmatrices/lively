#nullable enable
using System;
using System.Runtime.ExceptionServices;
using System.Threading.Tasks;

namespace Lively.Services
{
    // Track actual release tasks across retired frontend generations. Successful
    // completions are not retained; remember the first failure as a bounded
    // diagnostic and refuse to certify a successful drain after that failure.
    internal sealed class UiWriterReleaseTracker
    {
        private readonly object gate = new();
        private TaskCompletionSource? idle;
        private int pending;
        private Exception? firstFailure;

        internal void Track(Task<Exception?> release)
        {
            lock (gate)
            {
                if (pending++ == 0)
                    idle = new(TaskCreationOptions.RunContinuationsAsynchronously);
            }
            _ = ObserveAsync(release);
        }

        private async Task ObserveAsync(Task<Exception?> release)
        {
            Exception? failure;
            try { failure = await release.ConfigureAwait(false); }
            catch (Exception error) { failure = error; }
            lock (gate)
            {
                firstFailure ??= failure;
                if (--pending == 0)
                    idle!.TrySetResult();
            }
        }

        // Called after all owned UI exit attempts and transition completion.
        // In a successful shutdown no further releases can be registered.
        // Failed child cleanup remains a separate failure, with late callbacks
        // allowed to retire that child's writer if it eventually exits.
        internal async Task DrainAsync()
        {
            while (true)
            {
                Task wait;
                lock (gate)
                {
                    if (pending == 0)
                    {
                        if (firstFailure != null)
                            ExceptionDispatchInfo.Capture(firstFailure).Throw();
                        return;
                    }
                    wait = idle!.Task;
                }
                await wait.ConfigureAwait(false);
            }
        }
    }
}
