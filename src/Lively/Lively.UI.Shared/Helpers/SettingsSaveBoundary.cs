using System;
using System.Threading;

namespace Lively.UI.Shared.Helpers
{
    // Preserve the existing synchronous/dispatcher save ordering, but own
    // the exception boundary and report unconfirmed saves without retrying.
    public sealed class SettingsSaveBoundary
    {
        private readonly Action save;
        private readonly Action<Exception> log;
        private Exception lastFailure;

        public SettingsSaveBoundary(Action save, Action<Exception> log)
        {
            this.save = save ?? throw new ArgumentNullException(nameof(save));
            this.log = log ?? throw new ArgumentNullException(nameof(log));
        }

        public event Action<Exception> SaveFailed;
        public Exception LastFailure => Volatile.Read(ref lastFailure);

        public bool TrySave()
        {
            try
            {
                save();
                return true;
            }
            catch (Exception error)
            {
                Report(error);
                return false;
            }
        }

        public bool Queue(Func<Action, bool> enqueue)
        {
            try
            {
                if (enqueue(() => TrySave()))
                    return true;
                Report(new InvalidOperationException("Settings save was not queued."));
                return false;
            }
            catch (Exception error)
            {
                Report(error);
                return false;
            }
        }

        private void Report(Exception error)
        {
            Volatile.Write(ref lastFailure, error);
            Log(error);
            var handlers = SaveFailed;
            if (handlers == null)
                return;
            foreach (Action<Exception> handler in handlers.GetInvocationList())
            {
                try { handler(error); }
                catch (Exception notificationError) { Log(notificationError); }
            }
        }

        private void Log(Exception error)
        {
            // Diagnostics must not rethrow into a dispatcher or window-close
            // callback when the original save was already unconfirmed.
            try { log(error); }
            catch (Exception) { }
        }
    }
}
