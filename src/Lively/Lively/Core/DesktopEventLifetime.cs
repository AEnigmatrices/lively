#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Core
{
    // Track completion of event work, not just access to the mutation gate.
    // Keep the originating synchronization context and never invoke a handler
    // under this lifetime's lock. No new event admission after sealing.
    internal sealed class DesktopEventLifetime(Action<Exception, string> report)
    {
        private readonly object gate = new();
        private readonly CancellationTokenSource stop = new();
        private TaskCompletionSource? quiescence;
        private Task? drain;
        private int active;
        private bool sealedAdmission;

        internal bool TryRun(string source, Func<CancellationToken, Task> operation)
        {
            CancellationToken token;
            lock (gate)
            {
                if (sealedAdmission)
                    return false;
                if (active++ == 0)
                    quiescence = new(TaskCreationOptions.RunContinuationsAsynchronously);
                token = stop.Token;
            }

            _ = RunAsync(source, operation, token);
            return true;
        }

        private async Task RunAsync(string source, Func<CancellationToken, Task> operation, CancellationToken token)
        {
            try
            {
                token.ThrowIfCancellationRequested();
                await operation(token);
            }
            catch (OperationCanceledException error) when (token.IsCancellationRequested && error.CancellationToken == token) { }
            catch (Exception error)
            {
                try { report(error, source); }
                catch (Exception) { /* A diagnostic failure must not strand drain. */ }
            }
            finally
            {
                lock (gate)
                {
                    if (--active == 0)
                        quiescence!.TrySetResult();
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
                return drain = FinishAsync(stop.CancelAsync(),
                    active == 0 ? Task.CompletedTask : quiescence!.Task);
            }
        }

        private async Task FinishAsync(Task cancellation, Task work)
        {
            try { await Task.WhenAll(cancellation, work).ConfigureAwait(false); }
            finally { stop.Dispose(); }
        }
    }
}
