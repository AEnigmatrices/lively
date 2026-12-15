#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Core
{
    // History is read and updated under the desktop mutation gate.
    // Only completed recovery changes the recorded identity and timestamp.
    internal sealed class ExplorerRecoveryHistory(int initialPid, TimeProvider? clock = null)
    {
        private readonly TimeProvider time = clock ?? TimeProvider.System;
        private long? lastRecovery;
        internal int PreviousPid { get; private set; } = initialPid;

        internal bool IsNewExplorer(int pid) => pid != 0 && pid != PreviousPid;

        internal bool IsRepeatedCrash(double thresholdSeconds) =>
            lastRecovery.HasValue &&
            time.GetElapsedTime(lastRecovery.Value).TotalSeconds <= thresholdSeconds;

        internal void RecordRecovery(int pid)
        {
            PreviousPid = pid;
            lastRecovery = time.GetTimestamp();
        }
    }

    // A warning is advisory, not an ownership-bearing mutation. Never await
    // its dispatch under the desktop gate; join it through the event lifetime.
    internal sealed class ExplorerRecoveryWarning(DesktopEventLifetime lifetime)
    {
        private int pending;

        internal bool TryQueue(Func<CancellationToken, Task> notify)
        {
            if (Interlocked.Exchange(ref pending, 1) != 0)
                return false;

            if (lifetime.TryRun("Explorer recovery warning failed.", async token =>
            {
                try { await notify(token); }
                finally { Volatile.Write(ref pending, 0); }
            }))
                return true;

            Volatile.Write(ref pending, 0);
            return false;
        }
    }
}
