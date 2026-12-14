using System;
using System.Threading;

namespace Lively.ViewModels
{
    // All state transitions belong to the dialog's owning dispatcher.
    // The token may be requested from another thread; it never aborts an admitted save.
    internal sealed class PreviewDialogState
    {
        private readonly CancellationToken token;
        private bool saving;
        private bool terminal;

        internal PreviewDialogState(CancellationToken token) => this.token = token;
        internal bool CancellationRequested => token.IsCancellationRequested;

        internal bool TryBeginSave()
        {
            if (terminal || saving || CancellationRequested)
                return false;
            saving = true;
            return true;
        }

        internal bool TryCancel()
        {
            if (terminal || saving)
                return false;
            terminal = true;
            return true;
        }

        internal bool? FinishSave(bool committed)
        {
            if (!saving || terminal)
                throw new InvalidOperationException("No active preview save.");
            saving = false;
            if (committed || CancellationRequested)
            {
                terminal = true;
                return committed;
            }
            return null;
        }

        internal void MarkClosed() => terminal = true;
    }
}
