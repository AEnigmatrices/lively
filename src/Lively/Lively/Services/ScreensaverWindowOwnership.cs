using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading.Tasks;

namespace Lively.Services
{
    internal sealed class ScreensaverWindowCleanupException : Exception
    {
        internal ScreensaverWindowCleanupException(Exception initialization, Exception cleanup)
            : base("Screensaver window initialization and cleanup failed.", new AggregateException(initialization, cleanup)) { }
    }

    // Dispatcher-owned registry. A Close call alone is not confirmation.
    internal sealed class ScreensaverWindowOwnership<T> where T : class
    {
        private readonly HashSet<T> owned = new(ReferenceEqualityComparer.Instance);
        internal int Count => owned.Count;

        internal void Track(T window)
        {
            if (!owned.Add(window))
                throw new InvalidOperationException("Window already tracked.");
        }

        internal void ConfirmClosed(T window) => owned.Remove(window);

        internal void Close(T window, Action<T> close)
        {
            if (!owned.Contains(window))
                return;
            close(window);
            if (owned.Contains(window))
                throw new InvalidOperationException("Screensaver window closure was not confirmed.");
        }

        internal async Task CloseAsync(T window, Func<T, Task> close)
        {
            if (!owned.Contains(window))
                return;
            await close(window);
            if (owned.Contains(window))
                throw new InvalidOperationException("Screensaver window closure was not confirmed.");
        }

        internal void CloseAll(Action<T> close)
        {
            var errors = new List<Exception>();
            foreach (var window in new List<T>(owned))
            {
                try { Close(window, close); }
                catch (Exception error) { errors.Add(error); }
            }
            ThrowFailures(errors);
        }

        // Both lifetimes get an independent cleanup attempt. A fault in the
        // settings preview cannot prevent the full-screen drain (or vice versa).
        internal async Task DrainWithAsync(Action<T> close, Func<Task> drain)
        {
            var errors = new List<Exception>();
            try { CloseAll(close); }
            catch (Exception error) { errors.Add(error); }
            try { await drain(); }
            catch (Exception error) { errors.Add(error); }
            ThrowFailures(errors);
        }

        private static void ThrowFailures(List<Exception> errors)
        {
            if (errors.Count == 1)
                ExceptionDispatchInfo.Capture(errors[0]).Throw();
            if (errors.Count > 1)
                throw new AggregateException("Screensaver window cleanup failed.", errors);
        }

        internal async Task InitializeAsync(T window, Func<Task> initialize, Action<T> close)
        {
            try { await initialize(); }
            catch (Exception error)
            {
                try { Close(window, close); }
                catch (Exception cleanup) { throw new ScreensaverWindowCleanupException(error, cleanup); }
                throw;
            }
        }

        internal void Initialize(T window, Action initialize, Action<T> close)
        {
            try { initialize(); }
            catch (Exception error)
            {
                try { Close(window, close); }
                catch (Exception cleanup) { throw new ScreensaverWindowCleanupException(error, cleanup); }
                throw;
            }
        }
    }
}
