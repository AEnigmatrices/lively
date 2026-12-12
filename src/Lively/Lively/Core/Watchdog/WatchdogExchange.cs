using System;
using System.IO;
using System.Threading.Tasks;

namespace Lively.Core.Watchdog
{
    internal static class WatchdogExchange
    {
        // Bound both the pipe write and the acknowledgement read. On failure
        // the caller must retire this transport; never reuse it for another request.
        internal static void Require(TextWriter input, TextReader output, string command,
            string expected, TimeSpan timeout)
        {
            var exchange = Task.Run(async () =>
            {
                await input.WriteLineAsync(command).ConfigureAwait(false);
                await input.FlushAsync().ConfigureAwait(false);
                return await output.ReadLineAsync().ConfigureAwait(false);
            });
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
}
