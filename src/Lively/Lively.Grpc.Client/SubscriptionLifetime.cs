using System;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Grpc.Client
{
    // Stop is non-joining: a worker callback may itself request disposal.
    // Resources remain owned until both cancellation and worker completion.
    internal sealed class SubscriptionLifetime
    {
        private readonly CancellationTokenSource cancellation = new CancellationTokenSource();
        private readonly Task worker;
        private readonly Lazy<Task> stop;

        internal SubscriptionLifetime(Func<CancellationToken, Task> run, Action cleanup,
            Action<Exception> report)
        {
            var token = cancellation.Token;
            worker = Task.Run(() => run(token));
            stop = new Lazy<Task>(() => StopCoreAsync(cleanup, report),
                LazyThreadSafetyMode.ExecutionAndPublication);
        }

        internal Task Stop() => stop.Value;

        private async Task StopCoreAsync(Action cleanup, Action<Exception> report)
        {
            try
            {
                await Task.WhenAll(cancellation.CancelAsync(), worker).ConfigureAwait(false);
            }
            catch (Exception error)
            {
                report(error);
            }
            finally
            {
                try { cleanup(); }
                catch (Exception error) { report(error); }
                finally { cancellation.Dispose(); }
            }
        }
    }
}
