using Grpc.Core;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.RPC
{
    // Process-owned lifetime; no dependencies are disposed under admitted handlers.
    internal sealed class RpcServerLifetime
    {
        private readonly object gate = new object();
        private readonly CancellationTokenSource stopping = new CancellationTokenSource();
        private readonly TaskCompletionSource drained = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        private int active;
        private Task stop;

        internal IDisposable Enter()
        {
            lock (gate)
            {
                if (stop != null)
                    throw new RpcException(new Status(StatusCode.Unavailable, "Core is shutting down."));
                active++;
                return new Lease(this);
            }
        }

        internal CancellationTokenSource LinkCancellation(CancellationToken requestToken) =>
            CancellationTokenSource.CreateLinkedTokenSource(requestToken, stopping.Token);

        internal Task Stop()
        {
            lock (gate)
            {
                if (stop != null)
                    return stop;
                if (active == 0)
                    drained.TrySetResult();

                // CancelAsync schedules callbacks rather than executing them on
                // the caller's thread. The CTS is retained for process lifetime.
                stop = Task.WhenAll(stopping.CancelAsync(), drained.Task);
                return stop;
            }
        }

        internal async Task<bool> DrainThenAsync(Func<CancellationToken, Task<bool>> drainDesktop, CancellationToken token)
        {
            await Stop().WaitAsync(token);
            token.ThrowIfCancellationRequested();
            return await drainDesktop(token);
        }

        private void Leave()
        {
            lock (gate)
            {
                active--;
                if (stop != null && active == 0)
                    drained.TrySetResult();
            }
        }

        private sealed class Lease : IDisposable
        {
            private RpcServerLifetime owner;
            internal Lease(RpcServerLifetime owner) => this.owner = owner;

            public void Dispose() => Interlocked.Exchange(ref owner, null)?.Leave();
        }
    }
}
