using System;
using System.IO;
using System.Threading.Tasks;
using Lively.Services;

namespace Lively.Core.Watchdog
{
    internal static class WatchdogExchange
    {
        // Bound both the pipe write and the acknowledgement read. On failure
        // the caller must retire this transport; never reuse it for another request.
        internal static void Require(TextWriter input, TextReader output, string command,
            string expected, TimeSpan timeout, Action<Task>? started = null)
        {
            var exchange = Task.Run(async () =>
            {
                await input.WriteLineAsync(command).ConfigureAwait(false);
                await input.FlushAsync().ConfigureAwait(false);
                return await output.ReadLineAsync().ConfigureAwait(false);
            });
            started?.Invoke(exchange);
            try
            {
                var response = exchange.WaitAsync(timeout).GetAwaiter().GetResult();
                if (!string.Equals(response, expected, StringComparison.Ordinal))
                    throw new IOException("Watchdog acknowledgement missing or mismatched.");
            }
            catch
            {
                // Observe a late fault if a timed-out pipe operation ends later.
                _ = exchange.ContinueWith(task => { _ = task.Exception; },
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously);
                throw;
            }
        }
    }

    // One generation of acquired redirected streams. The service serializes
    // Require and Retire under its existing ownership gate.
    internal sealed class WatchdogTransport
    {
        private readonly TextWriter input;
        private readonly TextReader output;
        private Task exchange = Task.CompletedTask;
        private Task<Exception?>? retirement;
        private bool failed;

        internal WatchdogTransport(TextWriter input, TextReader output)
        {
            this.input = input;
            this.output = output;
        }

        internal void Require(string command, string expected, TimeSpan timeout)
        {
            if (failed || retirement != null)
                throw new InvalidOperationException("Watchdog transport is no longer usable.");

            try
            {
                WatchdogExchange.Require(input, output, command, expected, timeout,
                    started => exchange = started);
            }
            catch
            {
                failed = true;
                throw;
            }
        }

        // A timed-out exchange still owns both streams. Do not dispose them
        // concurrently with it or block the ownership gate waiting for it.
        internal Task<Exception?> Retire()
        {
            return retirement ??= Task.Run(async () =>
            {
                try { await exchange.ConfigureAwait(false); }
                catch { /* The exchange failure is already handled by the caller. */ }

                Exception? failure = null;
                try { input.Dispose(); }
                catch (Exception error) { failure = error; }
                try { output.Dispose(); }
                catch (Exception error)
                {
                    failure = failure == null ? error : new AggregateException(failure, error);
                }
                return failure;
            });
        }
    }

    // Retain actual retirement tasks across failed and replaced generations.
    internal sealed class WatchdogTransportRetirements
    {
        private readonly UiWriterReleaseTracker releases = new();

        internal void Track(Task<Exception?> retirement) => releases.Track(retirement);
        internal Task DrainAsync() => releases.DrainAsync();
    }
}
