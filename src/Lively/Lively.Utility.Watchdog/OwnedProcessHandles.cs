using Microsoft.Win32.SafeHandles;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Lively.Utility.Watchdog
{
    // Handles transferred from Core's actual launched Process objects.
    // Never reopen a process by PID during cleanup.
    internal sealed class OwnedProcessHandles : IDisposable
    {
        private readonly object gate = new object();
        private readonly Dictionary<Guid, SafeProcessHandle> handles = new Dictionary<Guid, SafeProcessHandle>();
        private bool closed;

        internal bool Add(Guid registration, SafeProcessHandle handle)
        {
            lock (gate)
            {
                if (closed || handles.ContainsKey(registration) || WaitForSingleObject(handle, 0) != 258)
                {
                    handle.Dispose();
                    return false;
                }
                handles.Add(registration, handle);
                return true;
            }
        }

        internal void Remove(Guid registration)
        {
            lock (gate)
            {
                if (handles.TryGetValue(registration, out var handle))
                {
                    handles.Remove(registration);
                    handle.Dispose();
                }
            }
        }

        internal void Clear()
        {
            lock (gate)
            {
                foreach (var handle in handles.Values)
                    handle.Dispose();
                handles.Clear();
            }
        }

        internal void TerminateRemaining()
        {
            lock (gate)
            {
                closed = true;
                foreach (var handle in handles.Values)
                {
                    if (WaitForSingleObject(handle, 0) == 258)
                        _ = TerminateProcess(handle, 1);
                    handle.Dispose();
                }
                handles.Clear();
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                closed = true;
                Clear();
            }
        }

        internal static bool WaitForParent(SafeProcessHandle parent) =>
            WaitForSingleObject(parent, uint.MaxValue) == 0;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool TerminateProcess(SafeProcessHandle process, uint exitCode);
    }
}
