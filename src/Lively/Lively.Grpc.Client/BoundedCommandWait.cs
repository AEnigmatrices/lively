using System;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Grpc.Client
{
    // Bounds the caller's asynchronous response wait, not execution on the server.
    // Never retry a command automatically: it may already have taken effect.
    internal static class BoundedCommandWait
    {
        internal static Task RunAsync(Func<CancellationToken, Task> invoke, TimeSpan budget) =>
            RunAsync<bool>(async token =>
            {
                await invoke(token).ConfigureAwait(false);
                return true;
            }, budget);

        internal static async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> invoke, TimeSpan budget,
            CancellationToken externalToken = default)
        {
            if (budget < TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(budget));

            externalToken.ThrowIfCancellationRequested();
            using var cancellation = new CancellationTokenSource();
            var operation = invoke(cancellation.Token);
            try
            {
                return await operation.WaitAsync(budget, externalToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (externalToken.IsCancellationRequested)
            {
                _ = ObserveAsync(operation);
                try { cancellation.Cancel(); }
                catch (AggregateException error)
                {
                    throw new OperationCanceledException("RPC wait cancelled and cancellation reported an error.", error, externalToken);
                }
                throw;
            }
            catch (TimeoutException)
            {
                // Even a transport that does not promptly honor cancellation
                // must not keep the caller waiting for its response.
                _ = ObserveAsync(operation);
                try { cancellation.Cancel(); }
                catch (AggregateException error)
                {
                    throw new TimeoutException("Command response timed out and cancellation reported an error.", error);
                }
                throw;
            }
        }

        private static async Task ObserveAsync(Task operation)
        {
            try { await operation.ConfigureAwait(false); }
            catch (Exception) { /* The original caller has already timed out. */ }
        }
    }
}
