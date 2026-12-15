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
            Action<Exception> report, Action shutdown, Func<Task>? drainScreensaver = null,
            Func<Task>? drainUi = null, Func<Task>? drainWatchdogRecovery = null,
            Func<Task>? drainPlayback = null, Func<Task>? drainPlayerInput = null,
            Func<Task>? drainWatchdogTransport = null)
        {
            using var cancellation = new CancellationTokenSource();
            // Begin screensaver drain before awaiting RPC quiescence: an admitted
            // RPC may itself be waiting for screensaver startup to finish.
            Task playback = drainPlayback == null ? Task.CompletedTask : InvokeTransportAsync(drainPlayback);
            Task watchdog = drainWatchdogRecovery == null ? Task.CompletedTask : InvokeTransportAsync(drainWatchdogRecovery);
            Task ui = drainUi == null ? Task.CompletedTask : InvokeTransportAsync(drainUi);
            Task screensaver = drainScreensaver == null ? Task.CompletedTask : InvokeTransportAsync(drainScreensaver);
            Task<bool> drain = InvokeDrainAsync(drainDesktop, cancellation.Token);
            Task transport = InvokeTransportAsync(stopTransport);
            Task owners = Task.WhenAll(drain, transport, screensaver, ui, watchdog, playback);
            // Player termination may be necessary to unblock a write. Join only
            // after the owner attempts settle, and within the same total budget.
            Task playerInput = drainPlayerInput == null ? Task.CompletedTask :
                DrainAfterOwnersAsync(owners, drainPlayerInput);
            Task watchdogTransport = drainWatchdogTransport == null ? Task.CompletedTask :
                DrainAfterOwnersAsync(owners, drainWatchdogTransport);
            // Keep the individual tasks so simultaneous failures remain visible.
            Task combined = Task.WhenAll(drain, transport, screensaver, ui, watchdog, playback,
                playerInput, watchdogTransport);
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
                // Await throws one underlying fault, while WhenAll retains all.
                // Report an already observed combined fault exactly once.
                if (combined.Exception is AggregateException faults &&
                    faults.InnerExceptions.Contains(error))
                {
                    report(faults.InnerExceptions.Count == 1 ? error : faults);
                }
                else
                {
                    report(error);
                    // A timeout can race with completion. Observe any remaining
                    // fault even if it completed just after the deadline; avoid
                    // observing a successful drain or the cancellation already reported.
                    if (!combined.IsCompletedSuccessfully &&
                        !(combined.IsCanceled && error is OperationCanceledException))
                        _ = ObserveAsync(combined, report);
                }
            }
            finally
            {
                shutdown();
            }
        }

        private static async Task<bool> InvokeDrainAsync(Func<CancellationToken, Task<bool>> drain,
            CancellationToken token) => await drain(token);

        private static async Task InvokeTransportAsync(Func<Task> stop) => await stop();

        private static async Task DrainAfterOwnersAsync(Task owners, Func<Task> drain)
        {
            try { await owners; }
            catch { /* Individual owner failures are retained by the combined task. */ }
            await drain();
        }

        private static async Task ObserveAsync(Task operation, Action<Exception> report)
        {
            try { await operation.ConfigureAwait(false); }
            catch (Exception error)
            {
                var faults = operation.Exception;
                report(faults != null && faults.InnerExceptions.Count > 1 ? faults : error);
            }
        }
    }
}
