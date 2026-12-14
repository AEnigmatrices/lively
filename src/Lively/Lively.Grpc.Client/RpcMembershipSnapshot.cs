using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Grpc.Client
{
    // Writers are serialized by the owner; membership is stable, items may be mutable.
    internal sealed class RpcMembershipSnapshot<T>
    {
        private ReadOnlyCollection<T> current = Array.AsReadOnly(Array.Empty<T>());

        internal ReadOnlyCollection<T> Current => Volatile.Read(ref current);

        internal async Task RefreshAsync(Func<Task<List<T>>> read, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var items = await read().ConfigureAwait(false);
            var next = Array.AsReadOnly(items.ToArray());
            token.ThrowIfCancellationRequested();
            Volatile.Write(ref current, next);
        }
    }
}
