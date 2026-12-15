#nullable enable
using System;

namespace Lively.Common.Services
{
    // Own the manager subscription and one exact source subscription.
    // Serialize transitions and model updates, but never invoke consumers
    // under the gate: a browser consumer can synchronously invoke its UI.
    internal sealed class NowPlayingSubscription<T> where T : class
    {
        private readonly object gate = new();
        private readonly Action attachManager, detachManager;
        private readonly Func<T?> acquire;
        private readonly Action<T> attach, detach;
        private bool running;
        private T? current;
        private long revision;

        internal NowPlayingSubscription(Action attachManager, Action detachManager,
            Func<T?> acquire, Action<T> attach, Action<T> detach)
        {
            this.attachManager = attachManager;
            this.detachManager = detachManager;
            this.acquire = acquire;
            this.attach = attach;
            this.detach = detach;
        }

        internal bool Start()
        {
            lock (gate)
            {
                if (running)
                    return false;
                running = true;
                try { attachManager(); }
                catch
                {
                    running = false;
                    throw;
                }
                return true;
            }
        }

        internal void Stop()
        {
            lock (gate)
            {
                if (!running)
                    return;
                running = false;
                revision++;
                try { detachManager(); }
                finally { Retire(); }
            }
        }

        private void Retire()
        {
            var old = current;
            current = null;
            if (old != null)
                detach(old);
        }

        internal void Refresh(Action<T?, long> update)
        {
            lock (gate)
            {
                if (!running)
                    return;
                revision++;
                Retire();
                var next = acquire();
                if (next != null)
                {
                    try { attach(next); }
                    catch
                    {
                        detach(next);
                        throw;
                    }
                }
                current = next;
                update(current, revision);
            }
        }

        internal void Read(T source, Action<T, long> update)
        {
            lock (gate)
            {
                if (running && ReferenceEquals(current, source))
                    update(source, revision);
            }
        }

        internal bool IsCurrent(long version)
        {
            lock (gate)
                return running && revision == version;
        }
    }
}
