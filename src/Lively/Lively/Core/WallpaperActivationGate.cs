using System;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Core
{
    // Successful readiness and transaction commit are independent signals.
    // Exactly one observer claims activation, regardless of arrival order.
    internal sealed class WallpaperActivationGate
    {
        private readonly object gate = new();
        private bool loaded;
        private bool committed;
        private bool retired;
        private bool claimed;

        internal bool IsActive
        {
            get { lock (gate) return committed && !retired; }
        }

        // Queue only final synchronous desktop side effects. The caller must
        // not await this while already owning the desktop mutation gate.
        // The per-instance lock is never held during native or user code.
        internal Task ApplyIfCurrentAsync(SemaphoreSlim mutationGate, Func<bool> relevant, Action apply,
            CancellationToken cancellationToken = default)
        {
            return DesktopMutationSequence.RunIfAsync(mutationGate,
                () => IsClaimedActive && relevant(),
                () =>
                {
                    if (IsClaimedActive)
                        apply();
                    return Task.CompletedTask;
                }, cancellationToken);
        }

        private bool IsClaimedActive
        {
            get { lock (gate) return claimed && committed && loaded && !retired; }
        }

        internal bool MarkLoaded()
        {
            lock (gate)
            {
                loaded = true;
                return TryClaim();
            }
        }

        internal bool Commit()
        {
            lock (gate)
            {
                committed = true;
                return TryClaim();
            }
        }

        internal void Retire()
        {
            lock (gate)
                retired = true;
        }

        private bool TryClaim()
        {
            if (retired || claimed || !loaded || !committed)
                return false;

            claimed = true;
            return true;
        }
    }
}
