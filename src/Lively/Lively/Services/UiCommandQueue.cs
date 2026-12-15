#nullable enable
using Lively.Core.Wallpapers;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace Lively.Services
{
    // One queue and writer per owned main UI. No worker acquires RunnerService's
    // ownership gate. A blocked native write occupies at most one worker here.
    internal sealed class UiCommandQueue
    {
        private readonly object gate = new();
        private readonly Queue<string> pending = new();
        private readonly PlayerInputStream input;
        private readonly Action<Exception> report;
        private readonly int capacity;
        private bool accepting = true, pumping;
        private Task? pumpTask;
        private Task<Exception?>? releaseTask;

        internal UiCommandQueue(TextWriter writer, Action<Exception> report, int capacity = 32)
        {
            if (capacity <= 0)
                throw new ArgumentOutOfRangeException(nameof(capacity));
            this.capacity = capacity;
            this.report = report;
            input = new PlayerInputStream(report);
            input.Attach(writer);
        }

        // Acceptance is not delivery. The limit counts pending commands, plus
        // at most one already admitted write. Never wait for pipe capacity.
        internal bool TryEnqueue(string command)
        {
            ArgumentNullException.ThrowIfNull(command);
            lock (gate)
            {
                if (!accepting || pending.Count >= capacity)
                    return false;
                pending.Enqueue(command);
                if (!pumping)
                {
                    pumping = true;
                    pumpTask = Task.Run(Pump);
                }
                return true;
            }
        }

        // Stop admitting commands and discard queued (not yet admitted) work.
        // An admitted write may still finish; it never targets another writer.
        internal int StopAdmission()
        {
            lock (gate)
            {
                accepting = false;
                int discarded = pending.Count;
                pending.Clear();
                return discarded;
            }
        }

        // Only call after confirmed process exit. PlayerInputStream retains the
        // actual writer until its active write returns, without blocking exit.
        internal Task<Exception?> ReleaseAfterExit()
        {
            lock (gate)
            {
                if (releaseTask != null)
                    return releaseTask;
                StopAdmission();
                // Release the writer without waiting under the queue gate.
                // Join the pump too, including any final fault reporting.
                return releaseTask = JoinReleaseAsync(input.Seal(), pumpTask ?? Task.CompletedTask);
            }
        }

        private static async Task<Exception?> JoinReleaseAsync(Task<Exception?> writer, Task pump)
        {
            await Task.WhenAll(writer, pump).ConfigureAwait(false);
            return await writer.ConfigureAwait(false);
        }

        private void Pump()
        {
            while (true)
            {
                string command;
                lock (gate)
                {
                    if (!accepting || pending.Count == 0)
                    {
                        pumping = false;
                        return;
                    }
                    command = pending.Dequeue();
                }

                try
                {
                    // Once dequeued, the write is admitted. Seal can still
                    // reject it if process exit has already been confirmed.
                    if (!input.TryWriteLine(command, () => true))
                        return;
                }
                catch (Exception error)
                {
                    int discarded = StopAdmission();
                    lock (gate) pumping = false;
                    // Do not replay a write whose delivery is uncertain.
                    try { report(new IOException($"UI command write failed; {discarded} queued command(s) discarded.", error)); }
                    catch (Exception) { /* Diagnostic callback cannot fault a detached worker. */ }
                    return;
                }
            }
        }
    }
}
