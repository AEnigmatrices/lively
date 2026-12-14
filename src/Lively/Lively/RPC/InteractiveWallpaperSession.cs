#nullable enable
using System;
using System.Threading;

namespace Lively.RPC
{
    // Non-queuing admission: the owner retains its lease through all cleanup.
    internal sealed class InteractiveWallpaperSession
    {
        private int occupied;

        internal IDisposable? TryEnter(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (Interlocked.CompareExchange(ref occupied, 1, 0) != 0)
                return null;

            var lease = new Lease(this);
            if (token.IsCancellationRequested)
            {
                lease.Dispose();
                token.ThrowIfCancellationRequested();
            }
            return lease;
        }

        private sealed class Lease : IDisposable
        {
            private InteractiveWallpaperSession? owner;
            internal Lease(InteractiveWallpaperSession owner) => this.owner = owner;

            public void Dispose()
            {
                var previous = Interlocked.Exchange(ref owner, null);
                if (previous != null)
                    Volatile.Write(ref previous.occupied, 0);
            }
        }

        internal static bool TryCleanup(Action action, Action<Exception> report)
        {
            try
            {
                action();
                return true;
            }
            catch (Exception error)
            {
                report(error);
                return false;
            }
        }

        internal static bool CleanupPlayer(Action close, Action dispose, Action<Exception> report)
        {
            bool closed = TryCleanup(close, report);
            bool disposed = TryCleanup(dispose, report);
            return closed && disposed;
        }
    }
}
