using System;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Grpc.Client
{
    // One read-only subscription attempt at a time; normal EOF is also reconnectable.
    internal static class SubscriptionLoop
    {
        internal static async Task RunAsync(Func<CancellationToken, Task> attempt,
            Func<CancellationToken, Task> delay, Action<Exception> report, CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await attempt(token).ConfigureAwait(false);
                }
                catch (Exception error)
                {
                    if (token.IsCancellationRequested)
                        return;
                    report(error);
                }

                if (token.IsCancellationRequested)
                    return;

                try
                {
                    await delay(token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    return;
                }
            }
        }
    }
}
