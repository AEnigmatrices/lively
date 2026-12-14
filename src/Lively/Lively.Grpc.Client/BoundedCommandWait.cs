using System;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Grpc.Client
{
    // Bounds the caller's asynchronous response wait, not execution on the server.
    // Never retry a command automatically: it may already have taken effect.
    internal static class BoundedCommandWait
    {
        internal static async Task RunAsync(Func<CancellationToken, Task> invoke, TimeSpan budget)
        {
            if (budget < TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(budget));

            using var cancellation = new CancellationTokenSource();
            var operation = invoke(cancellation.Token);
            try
            {
                await operation.WaitAsync(budget).ConfigureAwait(false);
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
