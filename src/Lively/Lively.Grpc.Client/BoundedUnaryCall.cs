using Grpc.Core;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Grpc.Client
{
    internal static class BoundedUnaryCall
    {
        internal static Task<T> RunAsync<T>(Func<CancellationToken, AsyncUnaryCall<T>> start, TimeSpan budget)
        {
            return BoundedCommandWait.RunAsync<T>(async token =>
            {
                using var call = start(token);
                return await call.ResponseAsync.ConfigureAwait(false);
            }, budget);
        }
    }
}
