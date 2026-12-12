using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace Lively.Services
{
    // RunnerService serializes access. The set contains only its own started
    // process objects, not externally discovered processes.
    internal sealed class UiProcessOwnership
    {
        private readonly HashSet<Process> children = new();

        internal void Track(Process child) => children.Add(child);
        internal bool Contains(Process child) => children.Contains(child);
        internal Process[] Snapshot() => children.ToArray();

        // Keep the watchdog registration until actual exit; a requested close
        // or a failed kill is not evidence that a child has terminated.
        internal bool TryReleaseExited(Process child, Action<Process> unregister)
        {
            if (!children.Contains(child) || !child.HasExited)
                return false;
            unregister(child);
            children.Remove(child);
            return true;
        }
    }
}
