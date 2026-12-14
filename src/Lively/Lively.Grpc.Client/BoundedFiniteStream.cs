using Grpc.Core;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Grpc.Client
{
    // Only for finite streams. One budget covers the whole enumeration.
    internal static class BoundedFiniteStream
    {
        internal static Task<List<T>> ReadAsync<T>(Func<CancellationToken, AsyncServerStreamingCall<T>> start,
            TimeSpan budget, CancellationToken externalToken = default)
        {
            return BoundedCommandWait.RunAsync<List<T>>(async token =>
            {
                using var call = start(token);
                var result = new List<T>();
                while (await call.ResponseStream.MoveNext(token).ConfigureAwait(false))
                {
                    token.ThrowIfCancellationRequested();
                    result.Add(call.ResponseStream.Current);
                }
                token.ThrowIfCancellationRequested();
                return result;
            }, budget, externalToken);
        }
    }
}
