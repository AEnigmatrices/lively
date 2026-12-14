#nullable enable
using System;
using System.Threading.Tasks;

namespace Lively.Services
{
    internal static class UiWindowRestore
    {
        // The caller owns identity validation and the native operation in each
        // sample. No ownership lock is held across an asynchronous delay.
        // The final sample preserves the original best-effort placement at
        // the deadline even if input idle was never observed.
        internal static async Task RunAsync(Func<bool, bool> sample, TimeSpan budget,
            TimeProvider? clock = null, Func<TimeSpan, Task>? delay = null)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(budget, TimeSpan.Zero);
            clock ??= TimeProvider.System;
            delay ??= duration => Task.Delay(duration);
            var started = clock.GetTimestamp();
            while (true)
            {
                var remaining = budget - clock.GetElapsedTime(started);
                bool final = remaining <= TimeSpan.Zero;
                if (sample(final) || final)
                    return;
                remaining = budget - clock.GetElapsedTime(started);
                if (remaining > TimeSpan.Zero)
                    await delay(remaining < TimeSpan.FromMilliseconds(25)
                        ? remaining : TimeSpan.FromMilliseconds(25));
            }
        }
    }
}
