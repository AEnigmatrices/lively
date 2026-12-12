using Microsoft.Win32.SafeHandles;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Lively.Core.Watchdog
{
    // Core holds a separate kernel handle for the entire registration lifetime.
    // Recovery never asks a Process object to open a PID again.
    internal sealed class WatchdogRegistration : IDisposable
    {
        private readonly SafeProcessHandle retained;
        internal Guid Id { get; } = Guid.NewGuid();

        internal WatchdogRegistration(Process child)
        {
            using var current = Process.GetCurrentProcess();
            retained = new SafeProcessHandle(WatchdogHandleTransfer.DuplicateFor(child, current, true), true);
        }

        internal bool IsAlive
        {
            get
            {
                var result = WaitForSingleObject(retained, 0);
                if (result == 258)
                    return true;
                if (result == 0)
                    return false;
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }
        }

        internal IntPtr TransferTo(Process destination) =>
            WatchdogHandleTransfer.DuplicateFor(retained, destination, true);

        public void Dispose() => retained.Dispose();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);
    }
}
