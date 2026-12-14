using Lively.Common.Helpers;
using Lively.Common.Helpers.Pinvoke;
using Lively.Common.Services;
using Lively.Core.Display;
using Lively.Core.Watchdog;
using Lively.Models;
using System.Threading.Tasks;
using System.Windows.Threading;
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows;
using UAC = UACHelper.UACHelper;

namespace Lively.Services
{
    public class RunnerService : IRunnerService
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
        private Process processUI;
        private Process restoreTarget;
        private UiCommandQueue mainCommands;
        private readonly UiProcessOwnership ownedUi = new();
        private readonly IWatchdogService watchdog;
        private readonly object uiGate = new();
        private bool disposedValue;
        private readonly IDisplayManager displayManager;
        private bool _isFirstRun = true;
        private NativeMethods.RECT prevWindowRect = new() { Left = 50, Top = 50, Right = 925, Bottom = 925 };
        private readonly string fileName, workingDirectory;

        public RunnerService(IDisplayManager displayManager, IWatchdogService watchdog)
        {
            this.displayManager = displayManager;
            this.watchdog = watchdog;

            if (UAC.IsElevated)
            {
                //Ref: https://github.com/rocksdanister/lively/issues/1060
                Logger.Warn("Process is running elevated, UI may not function properly.");
            }

            workingDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "plugins", "UI");
            fileName = Path.Combine(workingDirectory, ForkIdentity.UiExecutableName);
        }

        public void ShowUI()
        {
            ShowUI(null, "WM SHOW");
        }

        public void ShowAppUpdatePage()
        {
            ShowUI("--appUpdate true", "LM SHOWAPPUPDATEPAGE");
        }

        public void ShowCustomisWallpaperePanel()
        {
            lock (uiGate)
            {
                if (disposedValue)
                    return;
                try
                {
                    if (processUI == null)
                        StartOwnedUi("--trayWidget true", false);
                    else
                        QueueMainCommand("LM SHOWCUSTOMISEPANEL");
                }
                catch (Exception e) { Logger.Error(e); }
            }
        }

        public void RestartUI(string startArgs = null)
        {
            lock (uiGate)
            {
                if (disposedValue)
                    return;
                if (processUI != null && !StopOwnedUi(processUI, 500, true))
                    return; // Never replace a main UI that failed to stop.
                ShowUI(startArgs, null);
            }
        }

        public void CloseUI()
        {
            lock (uiGate)
            {
                if (processUI != null)
                    StopOwnedUi(processUI, 3500, true);
            }
        }

        public void SaveRectUI()
        {
            lock (uiGate)
            {
                if (processUI != null)
                    SaveWindowRect(processUI);
            }
        }

        public void SetBusyUI(bool isBusy)
        {
            lock (uiGate)
            {
                if (!disposedValue && processUI != null)
                    QueueMainCommand(isBusy ? "LM SHOWBUSY" : "LM HIDEBUSY");
            }
        }

        public IntPtr HwndUI
        {
            get { lock (uiGate) return processUI?.MainWindowHandle ?? IntPtr.Zero; }
        }

        public bool IsVisibleUI => NativeMethods.IsWindowVisible(HwndUI);

        private void ShowUI(string startArgs, string wmArgs)
        {
            lock (uiGate)
            {
                if (disposedValue)
                    return;
                try
                {
                    if (processUI != null)
                    {
                        if (wmArgs != null)
                            QueueMainCommand(wmArgs);
                        return;
                    }

                    var started = StartOwnedUi(startArgs ?? string.Empty, true);
                    if (!_isFirstRun && processUI == started)
                        ScheduleWindowRestore(started, prevWindowRect);
                    _isFirstRun = false;
                }
                catch (Exception e)
                {
                    Logger.Error(e);
                    _ = MessageBox.Show($"{Properties.Resources.LivelyExceptionGeneral}\nEXCEPTION:\n{e.Message}",
                        Properties.Resources.TextError, MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        // All creation and release paths are serialized by uiGate. A child is
        // registered before waiting for its window or enabling its exit event.
        private Process StartOwnedUi(string arguments, bool main)
        {
            if (PackageUtil.IsRunningAsPackaged)
                throw new InvalidOperationException("The fork supports unpackaged UI launch only.");

            var child = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = fileName,
                    RedirectStandardInput = main,
                    UseShellExecute = false,
                    Arguments = arguments,
                    WorkingDirectory = workingDirectory
                }
            };
            bool started = false;
            try
            {
                // Refuse to launch if watchdog startup itself fails.
                watchdog.Start();
                if (!watchdog.IsRunning)
                    throw new InvalidOperationException("Fork watchdog is unavailable.");

                started = child.Start();
                if (!started)
                    throw new InvalidOperationException("UI process did not start.");

                if (main)
                    processUI = child;
                ownedUi.Track(child);
                if (!watchdog.Add(child))
                    throw new InvalidOperationException("Could not register the owned UI process.");

                if (main)
                    mainCommands = new UiCommandQueue(child.StandardInput,
                        error => Logger.Error(error, "UI command stream failed."));

                child.Exited += Proc_UI_Exited;
                child.EnableRaisingEvents = true;
                return child;
            }
            catch
            {
                if (started)
                {
                    if (!StopOwnedUi(child, 0, false))
                        Logger.Error("Failed to stop UI after launch/registration failure.");
                }
                else
                    child.Dispose();
                throw;
            }
        }

        private bool StopOwnedUi(Process child, int gracefulTimeout, bool saveRect)
        {
            if (!ownedUi.Contains(child))
                return false;
            if (ReferenceEquals(processUI, child))
            {
                restoreTarget = null;
                StopMainCommands();
            }
            try
            {
                if (!child.HasExited)
                {
                    if (saveRect)
                        SaveWindowRect(child);
                    if (gracefulTimeout == 0 || !child.Responding ||
                        !child.CloseMainWindow() || !child.WaitForExit(gracefulTimeout))
                    {
                        child.Kill();
                        if (!child.WaitForExit(2000))
                            return false;
                    }
                }
                return ReleaseExitedUi(child);
            }
            catch (Exception e)
            {
                Logger.Error(e);
                return false;
            }
        }

        private bool ReleaseExitedUi(Process child)
        {
            if (!ownedUi.TryReleaseExited(child, watchdog.Remove))
                return false;
            child.Exited -= Proc_UI_Exited;
            if (ReferenceEquals(processUI, child))
            {
                restoreTarget = null;
                StopMainCommands();
                if (mainCommands != null)
                    _ = mainCommands.ReleaseAfterExit();
                mainCommands = null;
                processUI = null;
            }
            child.Dispose();
            return true;
        }

        // Caller holds uiGate. Queue admission is bounded and never waits for
        // the writer. Rejection is explicit; nothing is replayed on restart.
        private void QueueMainCommand(string command)
        {
            if (mainCommands == null || !mainCommands.TryEnqueue(command))
                Logger.Warn("UI command rejected: command queue unavailable, sealed or full.");
        }

        private void StopMainCommands()
        {
            var discarded = mainCommands?.StopAdmission() ?? 0;
            if (discarded != 0)
                Logger.Warn($"Discarded {discarded} queued UI command(s) during stop.");
        }

        private void Proc_UI_Exited(object sender, EventArgs e)
        {
            if (sender is not Process child)
                return;
            lock (uiGate)
            {
                try { ReleaseExitedUi(child); }
                catch (Exception error) { Logger.Error(error); }
            }
        }

        #region helpers

        private void SaveWindowRect(Process child)
        {
            var hwnd = child.MainWindowHandle;
            if (hwnd != IntPtr.Zero && NativeMethods.GetWindowRect(hwnd, out NativeMethods.RECT rect) != 0)
                prevWindowRect = rect;
        }

        private void ScheduleWindowRestore(Process child, NativeMethods.RECT rect)
        {
            restoreTarget = child;
            // Queue even on the dispatcher, so launch never waits for readiness.
            _ = Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Normal,
                new Action(async () =>
                {
                    try
                    {
                        await UiWindowRestore.RunAsync(final => TryRestoreWindow(child, rect, final),
                            TimeSpan.FromSeconds(5));
                    }
                    catch (Exception error) { Logger.Error(error, "UI window restoration failed."); }
                    finally
                    {
                        lock (uiGate)
                        {
                            if (ReferenceEquals(restoreTarget, child))
                                restoreTarget = null;
                        }
                    }
                }));
        }

        private bool TryRestoreWindow(Process child, NativeMethods.RECT rect, bool final)
        {
            lock (uiGate)
            {
                // Do not touch a disposed, stopping or superseded process.
                if (disposedValue || !ReferenceEquals(processUI, child) ||
                    !ReferenceEquals(restoreTarget, child) || !ownedUi.Contains(child) || child.HasExited)
                    return true;

                child.Refresh();
                bool idle = final || child.WaitForInputIdle(0);
                var hwnd = child.MainWindowHandle;
                if (hwnd == IntPtr.Zero || !idle)
                    return final;

                // Recheck actual window ownership before making native changes.
                if (NativeMethods.GetWindowThreadProcessId(hwnd, out int pid) == 0 ||
                    pid != child.Id || child.HasExited)
                    return final;

                NativeMethods.SetWindowPos(hwnd, 0, rect.Left, rect.Top,
                    rect.Right - rect.Left, rect.Bottom - rect.Top,
                    (int)NativeMethods.SetWindowPosFlags.SWP_SHOWWINDOW);

                // Preserve the disconnected-monitor fallback.
                if (!IsOnScreen(hwnd) && !child.HasExited &&
                    NativeMethods.GetWindowThreadProcessId(hwnd, out pid) != 0 && pid == child.Id)
                {
                    NativeMethods.SetWindowPos(hwnd, 0,
                        displayManager.PrimaryDisplayMonitor.Bounds.Left + 50,
                        displayManager.PrimaryDisplayMonitor.Bounds.Top + 50,
                        0, 0, (int)NativeMethods.SetWindowPosFlags.SWP_NOSIZE);
                }
                return true;
            }
        }

        /// <summary>
        /// Checks if Window is fully outside screen region.
        /// </summary>
        private bool IsOnScreen(IntPtr hwnd)
        {
            if (NativeMethods.GetWindowRect(hwnd, out NativeMethods.RECT winRect) != 0)
            {
                var rect = new Rectangle(
                    winRect.Left,
                    winRect.Top,
                    (winRect.Right - winRect.Left),
                    (winRect.Bottom - winRect.Top));
                return displayManager.DisplayMonitors.Any(s => s.WorkingArea.IntersectsWith(rect));
            }
            return false;
        }

        #endregion //helpers

        #region dispose

        protected virtual void Dispose(bool disposing)
        {
            lock (uiGate)
            {
                if (disposedValue)
                    return;
                disposedValue = true;
                if (disposing)
                {
                    foreach (var child in ownedUi.Snapshot())
                        StopOwnedUi(child, 0, false);
                }
            }
        }

        public void Dispose()
        {
            // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
            Dispose(disposing: true);
            GC.SuppressFinalize(this);
        }

        #endregion //dispose
    }
}
