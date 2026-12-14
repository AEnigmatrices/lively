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
