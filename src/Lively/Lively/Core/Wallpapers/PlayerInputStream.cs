#nullable enable
using System;
using System.IO;
using System.Threading.Tasks;
using Lively.Services;

namespace Lively.Core.Wallpapers
{
    // Owns the actual writer obtained from Process.StandardInput.
    // Closing the ownership boundary must not wait for an active pipe write.
    internal sealed class PlayerInputStream
    {
        private readonly object gate = new();
        private readonly object writeGate = new();
        private readonly Action<Exception> reportFailure;
        private readonly TaskCompletionSource<Exception?> released =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        // Configured by the factory before startup. Register only acquired writers.
        internal PlayerInputReleaseTracker? ReleaseTracker { private get; set; }
        internal PlayerOutputSendLifetime? OutputSends => ReleaseTracker?.OutputSends;
        private TextWriter? writer;
        private bool sealedInput;
        private bool writing;
        private bool releaseClaimed;

        internal PlayerInputStream(Action<Exception> reportFailure) =>
            this.reportFailure = reportFailure;

        internal void Attach(TextWriter input)
        {
            ArgumentNullException.ThrowIfNull(input);
            lock (gate)
            {
                if (sealedInput || writer != null)
                    throw new InvalidOperationException("Player input has already been assigned or closed.");
                writer = input;
                ReleaseTracker?.Track(released.Task);
            }
        }

        // Ordinary commands and the graceful close command share the same writer.
        // Eligibility is rechecked after waiting for another command.
        internal bool TryWriteLine(string message, Func<bool> canWrite)
        {
            lock (writeGate)
            {
                TextWriter current;
                lock (gate)
                {
                    if (sealedInput || writer == null || !canWrite())
                        return false;
                    current = writer;
                    writing = true;
                }

                try
                {
                    current.WriteLine(message);
                    return true;
                }
                finally
                {
                    lock (gate)
                    {
                        writing = false;
                        ScheduleReleaseIfReady();
                    }
                }
            }
        }

        // Seal only after confirmed exit (or before a launch that will never occur).
        // A running write keeps the writer until its finally block. No extra
        // cleanup worker waits for that write or disposes the writer concurrently.
        internal Task<Exception?> Seal()
        {
            lock (gate)
            {
                sealedInput = true;
                ScheduleReleaseIfReady();
                return released.Task;
            }
        }

        private void ScheduleReleaseIfReady()
        {
            // Called under gate. The disposal worker never holds this gate.
            if (!sealedInput || writing || releaseClaimed)
                return;

            releaseClaimed = true;
            var input = writer;
            writer = null;
            if (input == null)
            {
                released.TrySetResult(null);
                return;
            }

            _ = Task.Run(() =>
            {
                Exception? failure = null;
                try { input.Dispose(); }
                catch (Exception error)
                {
                    failure = error;
                    try { reportFailure(error); }
                    catch (Exception reportingError)
                    {
                        failure = new AggregateException(error, reportingError);
                    }
                }
                released.TrySetResult(failure);
            });
        }
    }

    // One application-scoped tracker, shared across transient wallpaper factories.
    // Use the same bounded completion bookkeeping as frontend writer retirement.
    internal sealed class PlayerInputReleaseTracker
    {
        private readonly UiWriterReleaseTracker releases = new();
        internal PlayerOutputSendLifetime OutputSends { get; } = new();

        internal void Track(Task<Exception?> release) => releases.Track(release);

        // Called only after wallpaper-producing shutdown participants settle.
        internal Task DrainAsync() => Task.WhenAll(OutputSends.SealAsync(), releases.DrainAsync());
    }
}
