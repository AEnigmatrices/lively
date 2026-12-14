#nullable enable
using System;
using System.Threading.Tasks;

namespace Lively.Services
{
    // All admission and publication is synchronized; callbacks own the actual
    // dispatcher work and never execute while the gate is held.
    internal sealed class ScreensaverTransitionCoordinator
    {
        private readonly object gate = new();
        private TaskCompletionSource? starting, stopping, stopRequested;
        private bool running, cleanupRequired, sealedForShutdown;

        internal bool IsRunning
        {
            get { lock (gate) return running; }
        }

        internal bool HasActivity
        {
            get { lock (gate) return running || cleanupRequired || starting != null || stopping != null; }
        }

        internal bool IsSealed
        {
            get { lock (gate) return sealedForShutdown; }
        }

        // Permanent admission barrier; safe to invoke before dispatching exit.
        // An admitted load still owns its resources until it finishes.
        internal void Seal()
        {
            TaskCompletionSource? request;
            lock (gate)
            {
                sealedForShutdown = true;
                request = stopRequested;
            }
            request?.TrySetResult();
        }

        private static TaskCompletionSource Signal() =>
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal Task StartAsync(Func<Task, Task<bool>> start, Func<Task>? rollback = null)
        {
            TaskCompletionSource completion, request;
            lock (gate)
            {
                // Preserve the existing refusal to restart during stop.
                if (sealedForShutdown || stopping != null)
                    return Task.CompletedTask;
                if (starting != null)
                    return starting.Task;
                if (cleanupRequired)
                    return Task.FromException(new InvalidOperationException("Screensaver cleanup is required before starting again."));
                if (running)
                    return Task.CompletedTask;

                starting = completion = Signal();
                stopRequested = request = Signal();
            }

            _ = RunStartAsync(start, request.Task, completion, rollback);
            return completion.Task;
        }

        private async Task RunStartAsync(Func<Task, Task<bool>> start, Task request, TaskCompletionSource completion, Func<Task>? rollback)
        {
            try
            {
                bool started = await start(request).ConfigureAwait(false);
                lock (gate)
                {
                    running = started;
                    starting = null;
                    stopRequested = null;
                    completion.TrySetResult();
                }
            }
            catch (Exception error)
            {
                bool cleaned = false;
                Exception failure = error;
                if (rollback != null)
                {
                    try
                    {
                        await rollback().ConfigureAwait(false);
                        cleaned = true;
                    }
                    catch (Exception cleanupError)
                    {
                        failure = new AggregateException("Screensaver startup and rollback failed.", error, cleanupError);
                    }
                }
                lock (gate)
                {
                    cleanupRequired = !cleaned;
                    starting = null;
                    stopRequested = null;
                    completion.TrySetException(failure);
                }
            }
        }

        internal Task StopAsync(Func<bool, Task> stop, Func<Task> notify)
        {
            TaskCompletionSource completion;
            Task? start;
            TaskCompletionSource? request;
            lock (gate)
            {
                if (stopping != null)
                    return stopping.Task;
                if (starting == null && !running && !cleanupRequired)
                    return Task.CompletedTask;

                stopping = completion = Signal();
                start = starting?.Task;
                request = stopRequested;
            }

            request?.TrySetResult();
            _ = RunStopAsync(stop, notify, start, completion);
            return completion.Task;
        }

        private async Task RunStopAsync(Func<bool, Task> stop, Func<Task> notify, Task? start,
            TaskCompletionSource completion)
        {
            Exception? failure = null;
            try
            {
                if (start != null)
                {
                    try { await start.ConfigureAwait(false); }
                    catch (Exception) { /* Start caller observes failure; cleanup is still required. */ }
                }

                bool wasRunning, needsStop;
                lock (gate)
                {
                    wasRunning = running;
                    needsStop = running || cleanupRequired;
                }

                if (needsStop)
                {
                    await stop(wasRunning).ConfigureAwait(false);
                    lock (gate)
                    {
                        running = false;
                        cleanupRequired = false;
                    }
                    // Notification is after state publication, but before new
                    // admission. Its failure cannot undo successful cleanup.
                    await notify().ConfigureAwait(false);
                }
            }
            catch (Exception error)
            {
                failure = error;
            }
            finally
            {
                lock (gate)
                {
                    stopping = null;
                    if (failure == null)
                        completion.TrySetResult();
                    else
                        completion.TrySetException(failure);
                }
            }
        }
    }
}
