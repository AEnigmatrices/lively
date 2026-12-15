using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Grpc.Client
{
    // One sequence per editable document. The wait for admission consumes
    // the same caller budget as the RPC response wait. This does not
    // guarantee server-side completion of a timed-out mutating RPC.
    internal sealed class SettingsRpcSequence
    {
        private readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);
        private readonly TimeSpan budget;

        internal SettingsRpcSequence(TimeSpan budget)
        {
            if (budget <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(budget));
            this.budget = budget;
        }

        internal async Task RunAsync(Func<TimeSpan, Task> operation)
        {
            var elapsed = Stopwatch.StartNew();
            if (!await gate.WaitAsync(budget).ConfigureAwait(false))
                throw new TimeoutException("Settings request timed out waiting for admission.");

            try
            {
                var remaining = budget - elapsed.Elapsed;
                if (remaining <= TimeSpan.Zero)
                    throw new TimeoutException("Settings request budget expired before admission.");
                await operation(remaining).ConfigureAwait(false);
            }
            finally
            {
                gate.Release();
            }
        }
    }
}
