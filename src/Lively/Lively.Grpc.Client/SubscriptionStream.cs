using Grpc.Core;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Grpc.Client
{
    // One attempt. The caller owns retry and lifetime policy.
    internal static class SubscriptionStream
    {
        internal static async Task ReadAsync<T>(Func<CancellationToken, AsyncServerStreamingCall<T>> start,
            Func<CancellationToken, Task> onOpened, Func<T, CancellationToken, Task> onMessage,
            CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            using var call = start(token);
            token.ThrowIfCancellationRequested();
            await onOpened(token).ConfigureAwait(false);
            while (!token.IsCancellationRequested &&
                await call.ResponseStream.MoveNext(token).ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                await onMessage(call.ResponseStream.Current, token).ConfigureAwait(false);
            }
        }
    }
}
