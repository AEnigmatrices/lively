using Grpc.Core;
using System;

namespace Lively.RPC
{
    // All current generated services use unary or server-streaming methods.
    // Other method types are deliberately not bound without an ownership policy.
    internal sealed class RpcAdmissionBinder : ServiceBinderBase
    {
        private readonly ServiceBinderBase inner;
        private readonly RpcServerLifetime lifetime;

        internal RpcAdmissionBinder(ServiceBinderBase inner, RpcServerLifetime lifetime)
        {
            this.inner = inner;
            this.lifetime = lifetime;
        }

        public override void AddMethod<TRequest, TResponse>(Method<TRequest, TResponse> method,
            UnaryServerMethod<TRequest, TResponse> handler)
        {
            if (handler == null)
                throw new ArgumentNullException(nameof(handler));
            inner.AddMethod(method, async (TRequest request, ServerCallContext context) =>
            {
                using var lease = lifetime.Enter();
                return await handler(request, context).ConfigureAwait(false);
            });
        }

        public override void AddMethod<TRequest, TResponse>(Method<TRequest, TResponse> method,
            ServerStreamingServerMethod<TRequest, TResponse> handler)
        {
            if (handler == null)
                throw new ArgumentNullException(nameof(handler));
            inner.AddMethod(method, async (TRequest request, IServerStreamWriter<TResponse> writer, ServerCallContext context) =>
            {
                using var lease = lifetime.Enter();
                await handler(request, writer, context).ConfigureAwait(false);
            });
        }
    }
}
