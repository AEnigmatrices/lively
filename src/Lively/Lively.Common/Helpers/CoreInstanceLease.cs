using System;
using System.Threading;

namespace Lively.Common.Helpers
{
    /// <summary>
    /// Uses named kernel object lifetime, not thread-affine mutex ownership.
    /// The session object excludes a second Core in the desktop session;
    /// the global per-user object excludes a second Core writing that user's data.
    /// Hold both handles for the entire production Core process lifetime.
    /// </summary>
    public sealed class CoreInstanceLease : IDisposable
    {
        private Mutex sessionMutex;
        private Mutex writerMutex;

        private CoreInstanceLease(Mutex sessionMutex, Mutex writerMutex)
        {
            this.sessionMutex = sessionMutex;
            this.writerMutex = writerMutex;
        }

        public static CoreInstanceLease TryAcquire(string sessionName, string writerName, out bool sameSession)
        {
            sameSession = false;
            Mutex session = null;
            Mutex writer = null;
            try
            {
                session = new Mutex(false, sessionName, out var sessionCreated);
                if (!sessionCreated)
                {
                    sameSession = true;
                    return null;
                }

                writer = new Mutex(false, writerName, out var writerCreated);
                if (!writerCreated)
                    return null;

                var lease = new CoreInstanceLease(session, writer);
                session = null;
                writer = null;
                return lease;
            }
            finally
            {
                writer?.Dispose();
                session?.Dispose();
            }
        }

        public void Dispose()
        {
            Interlocked.Exchange(ref sessionMutex, null)?.Dispose();
            Interlocked.Exchange(ref writerMutex, null)?.Dispose();
        }
    }
}
