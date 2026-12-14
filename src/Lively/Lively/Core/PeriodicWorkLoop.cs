#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Core
{
    // A single consumer serializes work even across stop/reconfiguration.
    // PeriodicTimer coalesces missed ticks; there is no queue of callbacks.
    internal sealed class PeriodicWorkLoop<T>
    {
        private sealed record Session(T Settings, PeriodicTimer Timer);
        private readonly object gate = new();
        private readonly TimeSpan period;
        private readonly TimeProvider clock;
        private readonly Func<T, Func<bool>, Task> work;
        private readonly Action<Exception> report;
        private Session? current;
        private Task? worker;
        private bool sealedAdmission;

        internal PeriodicWorkLoop(TimeSpan period, Func<T, Func<bool>, Task> work,
            Action<Exception> report, TimeProvider? clock = null)
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(period, TimeSpan.Zero);
            this.period = period;
            this.work = work;
            this.report = report;
            this.clock = clock ?? TimeProvider.System;
        }

        internal bool Start(T settings)
        {
            Session? retired;
            lock (gate)
            {
                if (sealedAdmission ||
                    (current != null && EqualityComparer<T>.Default.Equals(current.Settings, settings)))
                    return false;
                retired = current;
                current = new Session(settings, new PeriodicTimer(period, clock));
                worker ??= Task.Run(PumpAsync);
            }
            retired?.Timer.Dispose();
            return true;
        }

        internal bool Stop()
        {
            Session? retired;
            lock (gate)
            {
                retired = current;
                current = null;
            }
            retired?.Timer.Dispose();
            return retired != null;
        }

        // Stop permanently and join the admitted work, rather than merely
        // disposing the clock source. No cancellation of native callbacks.
        internal Task SealAsync()
        {
            Session? retired;
            Task completion;
            lock (gate)
            {
                sealedAdmission = true;
                retired = current;
                current = null;
                completion = worker ?? Task.CompletedTask;
            }
            retired?.Timer.Dispose();
            return completion;
        }

        private bool IsCurrent(Session session)
        {
            lock (gate)
                return ReferenceEquals(current, session);
        }

        private async Task PumpAsync()
        {
            while (true)
            {
                Session session;
                lock (gate)
                {
                    if (current == null)
                    {
                        worker = null;
                        return;
                    }
                    session = current;
                }

                bool tick;
                try { tick = await session.Timer.WaitForNextTickAsync().ConfigureAwait(false); }
                catch (Exception error)
                {
                    lock (gate)
                    {
                        if (ReferenceEquals(current, session))
                            current = null;
                    }
                    session.Timer.Dispose();
                    Report(error);
                    continue;
                }

                if (!tick)
                    continue;

                // Never execute native work on the thread that signals or
                // retires a timer, even if a pending tick is already available.
                await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
                if (!IsCurrent(session))
                    continue;

                try { await work(session.Settings, () => IsCurrent(session)).ConfigureAwait(false); }
                catch (Exception error) { Report(error); }
            }
        }

        private void Report(Exception error)
        {
            try { report(error); }
            catch (Exception) { /* Reporting must not strand worker ownership. */ }
        }
    }
}
