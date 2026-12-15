#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Common.Services
{
    // Single-use worker: sample, publish and release on one owned task.
    // Stop only requests cancellation; callers must not join on the UI thread.
    internal sealed class HardwareMonitorLifetime
    {
        private readonly object gate = new();
        private readonly Func<CancellationToken, Task> sample;
        private readonly Action release;
        private readonly Action<Exception> report;
        private readonly TimeProvider clock;
        private readonly TimeSpan interval;
        private CancellationTokenSource? cancellation;
        private Task? worker;

        internal HardwareMonitorLifetime(Func<CancellationToken, Task> sample,
            Action release, Action<Exception> report, TimeSpan interval, TimeProvider? clock = null)
        {
            if (interval <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(interval));
            this.sample = sample;
            this.release = release;
            this.report = report;
            this.interval = interval;
            this.clock = clock ?? TimeProvider.System;
        }

        internal void Start()
        {
            lock (gate)
            {
                if (worker != null)
                    throw new InvalidOperationException("Service once stopped cannot be restarted!");
                cancellation = new CancellationTokenSource();
                var token = cancellation.Token;
                worker = Task.Run(() => RunAsync(token));
            }
        }

        internal Task StopAsync()
        {
            lock (gate)
            {
                // Counters are acquired during construction, even if Start
                // is never called. Stop-before-start retires them too.
                if (worker == null)
                    worker = Task.Run(Release);
                else
                    cancellation?.Cancel();
                return worker;
            }
        }

        private async Task RunAsync(CancellationToken token)
        {
            try
            {
                while (!token.IsCancellationRequested)
                {
                    var started = clock.GetTimestamp();
                    try { await sample(token).ConfigureAwait(false); }
                    catch (OperationCanceledException) when (token.IsCancellationRequested) { break; }
                    catch (Exception error) { Report(error); }

                    // GPU sampling normally takes a second already. Only
                    // delay the remaining interval, including failure paths.
                    var remaining = interval - clock.GetElapsedTime(started);
                    if (remaining > TimeSpan.Zero)
                        await Task.Delay(remaining, clock, token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error) { Report(error); }
            finally
            {
                lock (gate)
                {
                    cancellation?.Dispose();
                    cancellation = null;
                }
                Release();
            }
        }

        private void Release()
        {
            try { release(); }
            catch (Exception error) { Report(error); }
        }

        private void Report(Exception error)
        {
            try { report(error); }
            catch { /* Reporting must not strand cleanup. */ }
        }
    }
}
