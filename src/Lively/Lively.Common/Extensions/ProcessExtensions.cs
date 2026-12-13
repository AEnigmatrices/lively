using Lively.Common.Helpers.Pinvoke;
using Lively.Models.Enums;
using System;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Common.Extensions
{
    public static class ProcessExtensions
    {
        /// <summary>
        /// Function to search for window of spawned program.
        /// </summary>
        public static Task<IntPtr> WaitForProcesWindow(this Process proc, int timeOut, CancellationToken ct, bool nativeSearch = false)
        {
            return WaitForWindowCore(proc, timeOut, ct, nativeSearch, false, false);
        }

        public static Task<IntPtr> WaitForProcessOrGameWindow(this Process proc, WallpaperType type, int timeOut, CancellationToken ct, bool nativeSearch = false)
        {
            return WaitForWindowCore(proc, timeOut, ct, nativeSearch, type == WallpaperType.godot, type != WallpaperType.godot);
        }

        private static Task<IntPtr> WaitForWindowCore(Process proc, int timeout, CancellationToken ct, bool nativeSearch, bool godot, bool checkUnity)
        {
            if (proc == null)
                return Task.FromResult(IntPtr.Zero);

            // Native input-idle waits are synchronous; do not block the caller's dispatcher.
            return Task.Run(() =>
            {
                proc.Refresh();
                return ProcessWindowStartup.WaitAsync(timeout, () => proc.HasExited,
                    milliseconds => proc.WaitForInputIdle(milliseconds),
                    () => godot ? FindWindowByProcessId(proc.Id, "Engine") : proc.GetProcessWindow(nativeSearch),
                    checkUnity ? (window, remaining) => TryAdvanceUnityDialog(proc, window, remaining) : null, ct);
            }, ct);
        }

        private static bool TryAdvanceUnityDialog(Process proc, IntPtr window, int remainingMilliseconds)
        {
            // Never search from a zero parent or send a message to another process's window.
            if (window == IntPtr.Zero || proc.HasExited ||
                NativeMethods.GetWindowThreadProcessId(window, out int windowPid) == 0 || windowPid != proc.Id)
                throw new InvalidOperationException("Program window ownership could not be confirmed.");

            var button = NativeMethods.FindWindowEx(window, IntPtr.Zero, "Button", "Play!");
            if (button == IntPtr.Zero)
                return false;

            if (proc.HasExited || NativeMethods.GetWindowThreadProcessId(button, out int buttonPid) == 0 || buttonPid != proc.Id)
                throw new InvalidOperationException("Program dialog ownership could not be confirmed.");

            // A hung dialog must not block Core or restart the startup budget.
            var result = NativeMethods.SendMessageTimeout(button, NativeMethods.BM_CLICK, IntPtr.Zero, IntPtr.Zero,
                NativeMethods.SendMessageTimeoutFlags.SMTO_ABORTIFHUNG | NativeMethods.SendMessageTimeoutFlags.SMTO_ERRORONEXIT,
                (uint)Math.Min(remainingMilliseconds, 1000), out _);
            if (result == IntPtr.Zero)
                throw new InvalidOperationException("Program startup dialog did not respond.");
            return true;
        }

        /// <summary>
        /// Retrieve window handle of process.
        /// </summary>
        /// <param name="proc">Process to search for.</param>
        /// <param name="nativeSearch">Use win32 method to find window.</param>
        /// <returns></returns>
        public static IntPtr GetProcessWindow(this Process proc, bool nativeSearch = false)
        {
            if (proc == null)
                return IntPtr.Zero;

            if (nativeSearch)
            {
                return FindWindowByProcessId(proc.Id);
            }
            else
            {
                proc.Refresh();
                //Issue(.net core) MainWindowHandle zero: https://github.com/dotnet/runtime/issues/32690
                return proc.MainWindowHandle;
            }
        }

        private static IntPtr FindWindowByProcessId(int pid, string windowClass = null)
        {
            IntPtr HWND = IntPtr.Zero;
            NativeMethods.EnumWindows(new NativeMethods.EnumWindowsProc((tophandle, topparamhandle) =>
            {
                _ = NativeMethods.GetWindowThreadProcessId(tophandle, out int cur_pid);
                if (cur_pid == pid)
                {
                    if (windowClass != null)
                    {
                        var name = new StringBuilder(256);
                        if (NativeMethods.GetClassName(tophandle, name, name.Capacity) == 0 ||
                            !string.Equals(name.ToString(), windowClass, StringComparison.Ordinal))
                            return true;
                    }
                    else if (!NativeMethods.IsWindowVisible(tophandle))
                    {
                        return true;
                    }
                    HWND = tophandle;
                    return false;
                }

                return true;
            }), IntPtr.Zero);

            return HWND;
        }
    }
}
