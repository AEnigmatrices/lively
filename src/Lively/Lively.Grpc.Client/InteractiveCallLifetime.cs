using Grpc.Core;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Grpc.Client
{
    // Interactive calls have no ordinary response deadline. Stop ends caller waits,
    // but owns admitted calls and cancellation resources until actual completion.
    internal sealed class InteractiveCallLifetime
    {
        private readonly object gate = new object();
        private readonly CancellationTokenSource cancellation = new CancellationTokenSource();
        private readonly TaskCompletionSource drained = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Action<Exception> report;
        private int active;
        private bool stopping;
        private Task stop;

        internal InteractiveCallLifetime(Action<Exception> report) => this.report = report;

        internal bool IsStopping
        {
            get { lock (gate) return stopping; }
        }

        internal async Task<T> RunAsync<T>(Func<CancellationToken, AsyncUnaryCall<T>> start)
        {
            CancellationToken token;
            lock (gate)
            {
                if (stopping)
                    throw new ObjectDisposedException(nameof(InteractiveCallLifetime));
                token = cancellation.Token;
                active++;
            }

            var operation = InvokeOwnedAsync(start, token);
            try
            {
                return await operation.WaitAsync(token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                _ = ObserveAsync(operation);
                throw;
            }
        }

        private async Task<T> InvokeOwnedAsync<T>(Func<CancellationToken, AsyncUnaryCall<T>> start, CancellationToken token)
        {
            try
            {
                token.ThrowIfCancellationRequested();
                using var call = start(token);
                return await call.ResponseAsync.ConfigureAwait(false);
            }
            finally
            {
                lock (gate)
                {
                    active--;
                    if (stopping && active == 0)
                        drained.TrySetResult();
                }
            }
        }

        internal Task Stop()
        {
            lock (gate)
            {
                if (stopping)
                    return stop;

                stopping = true;
                if (active == 0)
                    drained.TrySetResult();

                // Do not run cancellation callbacks or wait for calls on the caller's thread.
                stop = StopCoreAsync();
                return stop;
            }
        }

        private async Task StopCoreAsync()
        {
            try
            {
                await Task.WhenAll(cancellation.CancelAsync(), drained.Task).ConfigureAwait(false);
            }
            catch (Exception error)
            {
                report(error);
            }
            finally
            {
                cancellation.Dispose();
            }
        }

        private static async Task ObserveAsync(Task operation)
        {
            try { await operation.ConfigureAwait(false); }
            catch (Exception) { /* Caller has already stopped waiting. */ }
        }
    }
}
