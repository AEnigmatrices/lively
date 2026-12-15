#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Core.Wallpapers
{
    // One window-startup attempt. First terminal signal wins; failure never publishes a handle.
    // A result value (rather than a faulted background task) also permits exit before the waiter starts.
    internal sealed class PlayerWindowReadiness
    {
        internal static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(30);

        private readonly record struct Outcome(IntPtr Handle, IntPtr InputHandle, Exception? Error);
        private readonly TaskCompletionSource<Outcome> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal bool IsCompleted => completion.Task.IsCompleted;
        internal IntPtr Handle => completion.Task.IsCompletedSuccessfully ? completion.Task.Result.Handle : IntPtr.Zero;
        internal IntPtr InputHandle => completion.Task.IsCompletedSuccessfully ? completion.Task.Result.InputHandle : IntPtr.Zero;
        internal bool IsReady => Handle != IntPtr.Zero;

        internal bool TrySetHandle(IntPtr handle) => handle == IntPtr.Zero
            ? TryFail(new InvalidOperationException("Wallpaper player reported an empty window handle."))
            : completion.TrySetResult(new Outcome(handle, IntPtr.Zero, null));

        // Browser players must publish both handles in the same terminal outcome.
        internal bool TrySetHandles(IntPtr handle, IntPtr inputHandle) =>
            handle == IntPtr.Zero || inputHandle == IntPtr.Zero
                ? TryFail(new InvalidOperationException("Browser input/window handle NULL."))
                : completion.TrySetResult(new Outcome(handle, inputHandle, null));

        internal bool TryFail(Exception error)
        {
            ArgumentNullException.ThrowIfNull(error);
            return completion.TrySetResult(new Outcome(IntPtr.Zero, IntPtr.Zero, error));
        }

        internal async Task WaitAsync(TimeSpan timeout, CancellationToken cancellationToken = default,
            TimeProvider? clock = null)
        {
            if (timeout < TimeSpan.Zero || timeout > TimeSpan.FromMilliseconds(uint.MaxValue - 1))
                throw new ArgumentOutOfRangeException(nameof(timeout), "A finite startup timeout is required.");

            // Register caller cancellation first, preserving precedence when
            // cancellation is already requested and the budget is zero.
            using var cancellation = cancellationToken.Register(() =>
                TryFail(new OperationCanceledException(cancellationToken)));
            using var deadline = timeout == TimeSpan.Zero ? null :
                new CancellationTokenSource(timeout, clock ?? TimeProvider.System);
            using var expiry = deadline == null ? default(CancellationTokenRegistration) :
                deadline.Token.Register(() =>
                    TryFail(new TimeoutException("Wallpaper player window readiness timed out.")));

            if (timeout == TimeSpan.Zero)
                TryFail(new TimeoutException("Wallpaper player window readiness timed out."));

            var outcome = await completion.Task.ConfigureAwait(false);
            if (outcome.Error is not null)
                throw outcome.Error;
        }
    }
}
