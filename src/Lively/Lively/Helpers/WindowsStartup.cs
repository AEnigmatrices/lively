using Lively.Common.Helpers;
using Lively.Models;
using Microsoft.Win32;
using System;
using System.Threading.Tasks;
using Windows.ApplicationModel;

namespace Lively.Helpers
{
    public static class WindowsStartup
    {
        // The fork supports unpackaged desktop deployment only. Never modify a
        // historical Store startup task or the official application's Run value.
        public static Task<StartupTaskState> TrySetStartup(bool isStartWithWindow)
        {
            try
            {
                if (PackageUtil.IsRunningAsPackaged)
                    return Task.FromResult(StartupTaskState.Disabled);

                SetStartupRegistry(isStartWithWindow);
                return Task.FromResult(isStartWithWindow ? StartupTaskState.Enabled : StartupTaskState.Disabled);
            }
            catch
            {
                return Task.FromResult(StartupTaskState.Disabled);
            }
        }

        private static void SetStartupRegistry(bool isStartWithWindows)
        {
            const string runKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
            if (isStartWithWindows)
            {
                if (!ForkIdentity.TryGetStartupCommand(Environment.ProcessPath, ForkIdentity.UserInstallationRoot, out var command))
                    throw new InvalidOperationException("Startup requires the supported installed fork executable.");

                using var key = Registry.CurrentUser.CreateSubKey(runKey);
                key.SetValue(ForkIdentity.StartupRegistryValue, command, RegistryValueKind.String);
            }
            else
            {
                using var key = Registry.CurrentUser.OpenSubKey(runKey, writable: true);
                key?.DeleteValue(ForkIdentity.StartupRegistryValue, throwOnMissingValue: false);
            }
        }
    }
}
