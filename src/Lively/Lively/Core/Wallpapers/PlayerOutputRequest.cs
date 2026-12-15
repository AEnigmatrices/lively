#nullable enable
using System;
using System.Threading.Tasks;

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
            Task stopped, TimeSpan timeout, TimeProvider? clock = null)
        {
            ValidateTimeout(timeout);
            try
            {
                if (stopped.IsCompleted)
                    throw new OperationCanceledException("Wallpaper stopped.");
                subscribe();
                _ = Task.Run(() =>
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
                unsubscribe();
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
}
