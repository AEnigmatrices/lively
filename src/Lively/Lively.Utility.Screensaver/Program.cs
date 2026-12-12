using Lively.Models;
using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Lively.Utility.Screensaver
{
    /// <summary>
    /// Lightweight version of screensaver launcher.
    /// We rely on the installed app to communicate to the running instance.
    /// Low dependency libraries and .NET framework ensure final build size to be few kilobytes.
    /// </summary>
    internal class Program
    {
        static void Main(string[] args)
        {
            // Not possible to display screensaver in restricted lockscreen region since this utility and screensaver(s) are different applications.
            if (IsSystemLocked())
                return;

            var isRunning = IsAppMutexRunning(ForkIdentity.CoreMutex);
            var (option, hwnd) = ParseScreensaverArgs(args);
            var startArgs = option switch
            {
                ScreensaverOptions.show => !isRunning ? "screensaver --showExclusive true" : "screensaver --show true",
                ScreensaverOptions.preview => $"screensaver --preview {hwnd}",
                ScreensaverOptions.configure => "screensaver --configure true",
                ScreensaverOptions.undefined => string.Empty,
                _ => string.Empty,
            };

            // Incorrect argument, ignore || Do not launch new instance of app unless exclusive screensaver mode.
            if (option == ScreensaverOptions.undefined || (!isRunning && option != ScreensaverOptions.show))
                return;

            // Only the fork's x64 installer registration and fixed default root.
            // No fallback to the official executable, Store package, or PATH.
            try
            {
                if (TryGetForkExecutable(out string executable))
                {
                    using var process = Process.Start(new ProcessStartInfo
                    {
                        FileName = executable,
                        Arguments = startArgs,
                        WorkingDirectory = Path.GetDirectoryName(executable),
                        UseShellExecute = false
                    });
                }
            }
            catch { /* Fail closed if the fork installation cannot be resolved. */ }
        }

        // Ref: https://sites.harding.edu/fmccown/screensaver/screensaver.html
        // CC BY-SA 2.0
        private static (ScreensaverOptions, int) ParseScreensaverArgs(string[] args)
        {
            if (args.Length > 0)
            {
                string firstArgument = args[0].ToLower().Trim();
                string secondArgument = null;

                // Handle cases where arguments are separated by colon.
                // Examples: /c:1234567 or /P:1234567
                // ref: https://sites.harding.edu/fmccown/screensaver/screensaver.html
                if (firstArgument.Length > 2)
                {
                    secondArgument = firstArgument.Substring(3).Trim();
                    firstArgument = firstArgument.Substring(0, 2);
                }
                else if (args.Length > 1)
                    secondArgument = args[1];

                if (firstArgument == "/c")  // Configuration mode
                {
                    return (ScreensaverOptions.configure, 0);
                }
                else if (firstArgument == "/p") // Preview mode
                {
                    return int.TryParse(secondArgument, out int handle) && handle != 0
                        ? (ScreensaverOptions.preview, handle)
                        : (ScreensaverOptions.undefined, 0);
                }
                else if (firstArgument == "/s") // Full-screen mode
                {
                    return (ScreensaverOptions.show, 0);
                }
                else
                {
                    // Undefined argument
                    return (ScreensaverOptions.undefined, 0);
                }
            }
            else  // No arguments - treat like /c
            {
                return (ScreensaverOptions.configure, 0);
            }
        }

        private static bool TryGetForkExecutable(out string executable)
        {
            executable = null;
            // The launcher accepts only the standard per-user or machine-wide
            // fork root. Custom install roots are deliberately unsupported until
            // the distribution/installation acceptance milestone.
            var userRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs", ForkIdentity.Prefix);
            var machineRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                ForkIdentity.Prefix);

            var userPath = GetRegistryValue(RegistryHive.CurrentUser, ForkIdentity.InstallerRegistryPath,
                "Inno Setup: App Path", RegistryView.Registry64);
            if (userPath != null)
                return ForkLaunchPath.TryResolve(userPath, userRoot, out executable);

            var machinePath = GetRegistryValue(RegistryHive.LocalMachine, ForkIdentity.InstallerRegistryPath,
                "Inno Setup: App Path", RegistryView.Registry64);
            return ForkLaunchPath.TryResolve(machinePath, machineRoot, out executable);
        }

        private static bool IsSystemLocked()
        {
            bool result = false;
            var fHandle = GetForegroundWindow();
            try
            {
                GetWindowThreadProcessId(fHandle, out int processID);
                using Process fProcess = Process.GetProcessById(processID);
                result = fProcess.ProcessName.Equals("LockApp", StringComparison.OrdinalIgnoreCase);
            }
            catch { /* Ignore */ }
            return result;
        }

        private static bool IsAppMutexRunning(string mutexName)
        {
            Mutex mutex = null;
            try
            {
                return Mutex.TryOpenExisting(mutexName, out mutex);
            }
            finally
            {
                mutex?.Dispose();
            }
        }

        private static string GetRegistryValue(RegistryHive hive, string registryPath, string valueName, RegistryView view)
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var subKey = baseKey.OpenSubKey(registryPath);

            return subKey?.GetValue(valueName) as string;
        }

        private enum ScreensaverOptions
        {
            show,
            preview,
            configure,
            undefined
        }

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out int lpdwProcessId);
    }
}
