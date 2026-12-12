using Microsoft.Win32.SafeHandles;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Lively.Core.Watchdog
{
    internal static class WatchdogHandleTransfer
    {
        private const uint Synchronize = 0x00100000;
        private const uint ProcessTerminate = 0x0001;

        // Duplicate existing process handles; returned handle belongs to destination.
        internal static IntPtr DuplicateFor(Process source, Process destination, bool allowTermination) =>
            DuplicateFor(source.SafeHandle, destination, allowTermination);

        internal static IntPtr DuplicateFor(SafeProcessHandle source, Process destination, bool allowTermination)
        {
            if (!DuplicateHandle(GetCurrentProcess(), source, destination.SafeHandle,
                out var handle, Synchronize | (allowTermination ? ProcessTerminate : 0), false, 0))
                throw new Win32Exception(Marshal.GetLastWin32Error());

            return handle;
        }

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DuplicateHandle(IntPtr sourceProcess, SafeProcessHandle sourceHandle,
            SafeProcessHandle targetProcess, out IntPtr targetHandle, uint desiredAccess,
            [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, uint options);
    }
}
