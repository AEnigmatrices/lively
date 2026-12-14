using System;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Core
{
    // The application invokes this on its dispatcher. The timeout bounds
    // asynchronous drain/transport waits, not an already-entered native call.
    internal static class ApplicationShutdownSequence
    {
        internal static async Task RunAsync(Func<CancellationToken, Task<bool>> drainDesktop,
            Func<Task> stopTransport, Action disposeServices, TimeSpan budget,
            Action<Exception> report, Action shutdown, Func<Task>? drainScreensaver = null)
        {
            using var cancellation = new CancellationTokenSource();
            // Begin screensaver drain before awaiting RPC quiescence: an admitted
            // RPC may itself be waiting for screensaver startup to finish.
            Task screensaver = drainScreensaver == null ? Task.CompletedTask : InvokeTransportAsync(drainScreensaver);
            Task<bool> drain = InvokeDrainAsync(drainDesktop, cancellation.Token);
            Task transport = InvokeTransportAsync(stopTransport);
            Task combined = Task.WhenAll(drain, transport, screensaver);
            try
            {
                await combined.WaitAsync(budget);
                if (!await drain)
                    throw new InvalidOperationException("Desktop shutdown did not release all ownership.");

                // Dispose only after all operations have completed successfully.
                disposeServices();
            }
            catch (Exception error)
            {
                cancellation.Cancel();
                report(error);
                // Never dispose dependencies underneath a late continuation.
                // Observe any late failure even though application exit proceeds.
                _ = ObserveAsync(combined, report);
            }
            finally
            {
                shutdown();
            }
        }

        private static async Task<bool> InvokeDrainAsync(Func<CancellationToken, Task<bool>> drain,
            CancellationToken token) => await drain(token);

        private static async Task InvokeTransportAsync(Func<Task> stop) => await stop();

        private static async Task ObserveAsync(Task operation, Action<Exception> report)
        {
            try { await operation.ConfigureAwait(false); }
            catch (Exception error) { report(error); }
        }
    }
}
