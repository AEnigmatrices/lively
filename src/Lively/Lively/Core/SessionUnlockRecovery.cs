#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Core
{
    // One owned unlock recovery at a time. Cancellation retires settling and
    // queued gate acquisition, not a mutation that has already been admitted.
    internal sealed class SessionUnlockRecovery(Action<Exception> report)
    {
        private readonly object gate = new();
        private readonly CancellationTokenSource stop = new();
        private TaskCompletionSource? active;
        private Task? drain;
        private bool sealedAdmission;

        internal bool TrySchedule(Func<CancellationToken, Task> operation)
        {
            TaskCompletionSource completion;
            CancellationToken token;
            lock (gate)
            {
                if (sealedAdmission || active != null)
                    return false;
                active = completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
                token = stop.Token;
            }

            // Preserve the caller's synchronization context. Publish ownership
            // before invoking work, and do not call external code under gate.
            _ = RunAsync(operation, token, completion);
            return true;
        }

        private async Task RunAsync(Func<CancellationToken, Task> operation,
            CancellationToken token, TaskCompletionSource completion)
        {
            try
            {
                token.ThrowIfCancellationRequested();
                await operation(token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error)
            {
                try { report(error); }
                catch (Exception) { /* Reporting must not strand admission. */ }
            }
            finally
            {
                lock (gate)
                {
                    active = null;
                    completion.TrySetResult();
                }
            }
        }

        internal Task SealAsync()
        {
            lock (gate)
            {
                if (drain != null)
                    return drain;
                sealedAdmission = true;
                // CancelAsync signals cancellation synchronously but runs
                // registered callbacks asynchronously, outside this call stack.
                return drain = FinishSealAsync(stop.CancelAsync(), active?.Task ?? Task.CompletedTask);
            }
        }

        private async Task FinishSealAsync(Task cancellation, Task operation)
        {
            try { await Task.WhenAll(cancellation, operation).ConfigureAwait(false); }
            finally { stop.Dispose(); }
        }

        internal static async Task RecoverAsync(SemaphoreSlim mutationGate,
            Func<bool> shouldSettle, Func<bool> shouldRecover, Func<Task> recover,
            CancellationToken token, TimeProvider? clock = null)
        {
            token.ThrowIfCancellationRequested();
            if (shouldSettle())
                await Task.Delay(TimeSpan.FromSeconds(1), clock ?? TimeProvider.System, token);

            await mutationGate.WaitAsync(token);
            try
            {
                token.ThrowIfCancellationRequested();
                if (shouldRecover())
                    await recover();
            }
            finally { mutationGate.Release(); }
        }
    }
}
