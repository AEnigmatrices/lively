#nullable enable
using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Services
{
    // Seal without waiting for the native ownership gate. One worker drains
    // admitted work; a failed attempt stays observable and is not silently retried.
    internal sealed class UiShutdownDrain
    {
        private int sealedAdmission;
        private readonly Lazy<Task> drain;

        internal UiShutdownDrain(Func<Task> cleanup) =>
            drain = new Lazy<Task>(() => Task.Run(cleanup));

        internal bool IsSealed => Volatile.Read(ref sealedAdmission) != 0;

        internal void Seal() => Interlocked.Exchange(ref sealedAdmission, 1);

        internal Task RunAsync()
        {
            Seal();
            return drain.Value;
        }

        // Writer release can depend on process exit. Always attempt child
        // cleanup first; preserve both failures and never join under uiGate.
        internal static async Task DrainThenReleaseAsync(Action children, Func<Task> release)
        {
            Exception? childFailure = null;
            try { children(); }
            catch (Exception error) { childFailure = error; }
            try { await release().ConfigureAwait(false); }
            catch (Exception error) when (childFailure != null)
            {
                throw new AggregateException(childFailure, error);
            }
            if (childFailure != null)
                ExceptionDispatchInfo.Capture(childFailure).Throw();
        }

        // Every child is attempted, and release itself must confirm exit.
        // The caller reserves the snapshot until this operation completes.
        internal static void DrainChildren<T>(IEnumerable<T> children, Action<T> stop, Func<T, bool> release)
        {
            var failures = new List<Exception>();
            foreach (var child in children)
            {
                try { stop(child); }
                catch (Exception error) { failures.Add(error); }
                try
                {
                    if (!release(child))
                        throw new InvalidOperationException("Owned UI process exit was not confirmed.");
                }
                catch (Exception error) { failures.Add(error); }
            }

            if (failures.Count == 1)
                ExceptionDispatchInfo.Capture(failures[0]).Throw();
            if (failures.Count > 1)
                throw new AggregateException("UI shutdown cleanup failed.", failures);
        }
    }
}
