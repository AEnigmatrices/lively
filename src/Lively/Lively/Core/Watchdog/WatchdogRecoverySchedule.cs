#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Core.Watchdog
{
    // Recovery is opportunistic, never queued behind an explicit registration
    // or removal. Explicit operations remain available after recovery is sealed.
    internal sealed class WatchdogRecoverySchedule
    {
        private readonly PeriodicWorkLoop<bool> loop;

        internal WatchdogRecoverySchedule(object ownershipGate, Func<bool> shouldRecover,
            Action recover, Action<Exception> report, TimeProvider? clock = null)
        {
            loop = new PeriodicWorkLoop<bool>(TimeSpan.FromSeconds(5), (_, isCurrent) =>
            {
                TryRecover(ownershipGate, isCurrent, shouldRecover, recover);
                return Task.CompletedTask;
            }, report, clock);
        }

        // Caller owns the watchdog gate. Duplicate registration does not
        // postpone recovery; the schedule follows whether any handles remain.
        internal void SetRequired(bool required)
        {
            if (required)
                loop.Start(true);
            else
                loop.Stop();
        }

        internal Task SealAsync() => loop.SealAsync();

        internal static bool TryRecover(object ownershipGate, Func<bool> isCurrent,
            Func<bool> shouldRecover, Action recover)
        {
            if (!Monitor.TryEnter(ownershipGate))
                return false;
            try
            {
                if (!isCurrent() || !shouldRecover())
                    return false;
                recover();
                return true;
            }
            finally { Monitor.Exit(ownershipGate); }
        }
    }
}
