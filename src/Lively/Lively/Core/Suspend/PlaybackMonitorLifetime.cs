#nullable enable
using System;
using System.Threading;

namespace Lively.Core.Suspend
{
    // Timer control is serialized; never run playback evaluation or a
    // subscriber under this gate. The actual tick remains dispatcher-owned.
    internal sealed class PlaybackMonitorLifetime(Action startTimer, Action stopTimer)
    {
        private readonly object gate = new();
        private bool requested, timerRunning, evaluating;
        private int deferrals, sealedAdmission;

        internal bool IsSealed => Volatile.Read(ref sealedAdmission) != 0;

        // Can be called from an RPC worker without joining the dispatcher.
        internal void Seal() => Interlocked.Exchange(ref sealedAdmission, 1);

        internal void Start()
        {
            lock (gate)
            {
                if (IsSealed)
                    return;
                requested = true;
                Reconcile();
            }
        }

        internal void Stop()
        {
            lock (gate)
            {
                requested = false;
                Reconcile();
            }
        }

        internal IDisposable Defer(Action play)
        {
            lock (gate)
            {
                if (IsSealed)
                    return new Lease(null);
                deferrals++;
                try { Reconcile(); }
                catch { deferrals--; throw; }
            }

            var lease = new Lease(this);
            try
            {
                if (!IsSealed)
                    play();
                return lease;
            }
            catch
            {
                lease.Dispose();
                throw;
            }
        }

        private void Release()
        {
            lock (gate)
            {
                deferrals--;
                Reconcile();
            }
        }

        private void Reconcile()
        {
            bool shouldRun = !IsSealed && requested && deferrals == 0;
            if (shouldRun == timerRunning)
                return;
            if (shouldRun)
                startTimer();
            else
                stopTimer();
            timerRunning = shouldRun;
        }

        internal bool TryBeginTick()
        {
            lock (gate)
            {
                if (IsSealed || !requested || deferrals != 0 || evaluating)
                    return false;
                evaluating = true;
                return true;
            }
        }

        internal void EndTick()
        {
            lock (gate)
                evaluating = false;
        }

        private sealed class Lease(PlaybackMonitorLifetime? owner) : IDisposable
        {
            private PlaybackMonitorLifetime? lifetime = owner;
            public void Dispose() => Interlocked.Exchange(ref lifetime, null)?.Release();
        }
    }
}
