#nullable enable
using System;
using System.Threading.Tasks;

namespace Lively.Services
{
    // All methods are called under RunnerService's ownership gate.
    // The admitted caller retains the main process until stop and any
    // replacement decision are complete. Other callers join outside the gate.
    internal sealed class UiMainTransition
    {
        private TaskCompletionSource? pending;
        internal bool IsActive => pending != null;
        internal bool RestartRequested { get; private set; }
        internal Task Completion => pending?.Task ?? Task.CompletedTask;

        internal bool TryBegin(bool restart, out Task completion)
        {
            if (pending != null)
            {
                // A close arriving before the replacement decision wins.
                // Repeated restart must not schedule a second replacement.
                if (!restart)
                    RestartRequested = false;
                completion = pending.Task;
                return false;
            }

            pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            RestartRequested = restart;
            completion = pending.Task;
            return true;
        }

        internal void Complete()
        {
            var current = pending ?? throw new InvalidOperationException("No UI transition is active.");
            pending = null;
            RestartRequested = false;
            current.TrySetResult();
        }
    }
}
