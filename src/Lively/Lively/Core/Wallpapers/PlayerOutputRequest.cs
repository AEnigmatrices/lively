#nullable enable
using System;
using System.Threading.Tasks;
using Lively.Services;

namespace Lively.Core.Wallpapers
{
    // One output subscription per request. Completion is a value, not a faulted
    // task, so a late response cannot create an unobserved exception.
    internal sealed class PlayerOutputRequest
    {
        private readonly Func<string, bool> matches;
        private readonly TaskCompletionSource<Exception?> completion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal PlayerOutputRequest(Func<string, bool> matches) => this.matches = matches;

        internal void Observe(string? line)
        {
            if (completion.Task.IsCompleted)
                return;
            if (line == null)
            {
                completion.TrySetResult(new InvalidOperationException("Process output closed."));
                return;
            }
            if (string.IsNullOrWhiteSpace(line))
                return;

            try
            {
                if (matches(line))
                    completion.TrySetResult(null);
            }
            catch (Exception error)
            {
                completion.TrySetResult(error);
            }
        }

        // The synchronous send may block; it must not hold up the request deadline
        // or handler removal. Normal command delivery is reviewed separately.
        internal async Task RunAsync(Action subscribe, Action unsubscribe, Action send,
            Task stopped, TimeSpan timeout, TimeProvider? clock = null,
            PlayerOutputSendLifetime? lifetime = null)
        {
            ValidateTimeout(timeout);
            var reservation = lifetime?.TryReserve();
            if (lifetime != null && reservation == null)
                throw new OperationCanceledException("Wallpaper output requests are stopping.");
            Task worker = Task.CompletedTask;
            try
            {
                if (stopped.IsCompleted)
                    throw new OperationCanceledException("Wallpaper stopped.");
                subscribe();
                worker = Task.Run(() =>
                {
                    if (stopped.IsCompleted || completion.Task.IsCompleted)
                        return;
                    try { send(); }
                    catch (Exception error) { completion.TrySetResult(error); }
                });

                await WaitUntilReadyAsync(completion.Task, stopped, timeout, clock).ConfigureAwait(false);
                var error = await completion.Task.ConfigureAwait(false);
                if (error != null)
                    throw error;
            }
            finally
            {
                // Mark terminal before detaching; late callbacks become no-ops.
                completion.TrySetResult(new OperationCanceledException("Output request ended."));
                try { unsubscribe(); }
                finally
                {
                    if (reservation != null)
                        _ = PlayerOutputSendLifetime.CompleteAsync(worker, reservation);
                }
            }
        }

        internal static async Task WaitUntilReadyAsync(Task ready, Task stopped, TimeSpan timeout,
            TimeProvider? clock = null)
        {
            ValidateTimeout(timeout);
            if (stopped.IsCompleted)
                throw new OperationCanceledException("Wallpaper stopped.");
            await Task.WhenAny(ready, stopped).WaitAsync(timeout, clock ?? TimeProvider.System).ConfigureAwait(false);
            if (stopped.IsCompleted)
                throw new OperationCanceledException("Wallpaper stopped.");
            await ready.ConfigureAwait(false);
        }

        private static void ValidateTimeout(TimeSpan timeout)
        {
            if (timeout <= TimeSpan.Zero || timeout.TotalMilliseconds > uint.MaxValue - 1)
                throw new ArgumentOutOfRangeException(nameof(timeout));
        }
    }

    // Own a reservation before attaching a handler, and retain it until both
    // handler detachment and the actual worker have settled. Request timeout
    // does not mean the underlying synchronous command has finished.
    internal sealed class PlayerOutputSendLifetime
    {
        private readonly object gate = new();
        private readonly UiWriterReleaseTracker pending = new();
        private bool sealedAdmission;

        internal TaskCompletionSource<Exception?>? TryReserve()
        {
            lock (gate)
            {
                if (sealedAdmission)
                    return null;
                var completion = new TaskCompletionSource<Exception?>(
                    TaskCreationOptions.RunContinuationsAsynchronously);
                pending.Track(completion.Task);
                return completion;
            }
        }

        internal static async Task CompleteAsync(Task worker,
            TaskCompletionSource<Exception?> completion)
        {
            Exception? failure = null;
            try { await worker.ConfigureAwait(false); }
            catch (Exception error) { failure = error; }
            completion.TrySetResult(failure);
        }

        internal Task SealAsync()
        {
            lock (gate)
                sealedAdmission = true;
            return pending.DrainAsync();
        }
    }
}
