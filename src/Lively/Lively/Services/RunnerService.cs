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
        private readonly UiWriterReleaseTracker writerReleases = new();
        private readonly IWatchdogService watchdog;
        private readonly object uiGate = new();
        private readonly UiMainTransition mainTransition = new();
        private readonly UiShutdownDrain shutdownDrain;
        private bool drainingOwnedUi;
        private readonly IDisplayManager displayManager;
        private bool _isFirstRun = true;
        private NativeMethods.RECT prevWindowRect = new() { Left = 50, Top = 50, Right = 925, Bottom = 925 };
        private readonly string fileName, workingDirectory;

        public RunnerService(IDisplayManager displayManager, IWatchdogService watchdog)
        {
            this.displayManager = displayManager;
            this.watchdog = watchdog;
            shutdownDrain = new UiShutdownDrain(DrainOwnedUiAsync);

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
                if (shutdownDrain.IsSealed || mainTransition.IsActive)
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

        public void RestartUI(string startArgs = null) => TransitionMainUiAsync(true, startArgs).GetAwaiter().GetResult();

        public void CloseUI() => TransitionMainUiAsync(false, null).GetAwaiter().GetResult();

        // Preserve IRunnerService for existing callers. Core's asynchronous
        // entry points use the actual owned runner when available.
        internal static Task CloseAsync(IRunnerService runner) =>
            runner is RunnerService owned ? owned.TransitionMainUiAsync(false, null) : Task.Run(runner.CloseUI);

        internal static Task RestartAsync(IRunnerService runner, string startArgs = null) =>
            runner is RunnerService owned ? owned.TransitionMainUiAsync(true, startArgs) :
                Task.Run(() => runner.RestartUI(startArgs));

        private Task TransitionMainUiAsync(bool restart, string startArgs)
        {
            lock (uiGate)
            {
                if (shutdownDrain.IsSealed)
                    return Task.CompletedTask;
                if (!mainTransition.IsActive && processUI == null && !restart)
                    return Task.CompletedTask;

                if (!mainTransition.TryBegin(restart, out var completion))
                    return completion;

                var child = processUI;
                restoreTarget = null;
                StopMainCommands();
                // Only the admitted transition schedules a worker. Joiners
                // receive its same completion task, not another blocked worker.
                mainTransition.Schedule(() => RunMainTransition(child, restart, startArgs));
                return completion;
            }
        }

        private void RunMainTransition(Process child, bool restart, string startArgs)
        {
            try
            {
                if (child != null)
                {
                    // Geometry capture is best effort; never let it prevent stop.
                    try { SaveWindowRect(child); }
                    catch (Exception error) { Logger.Error(error, "UI rectangle capture failed."); }
                    StopChild(child, restart ? 500 : 3500);
                }
            }
            finally
            {
                lock (uiGate)
                {
                    try
                    {
                        // Exited callbacks defer release while this reservation
                        // is active. Recheck even if the stop attempt failed.
                        bool released = child == null || ReleaseExitedUi(child);
                        if (!released)
                            Logger.Warn("UI process exit not confirmed; retaining ownership.");
                        if (released && mainTransition.RestartRequested && !shutdownDrain.IsSealed)
                            ShowUI(startArgs, null, allowDuringTransition: true);
                    }
                    catch (Exception error) { Logger.Error(error, "UI transition cleanup failed."); }
                    finally { mainTransition.Complete(); }
                }
            }
        }

        public void SaveRectUI()
        {
            lock (uiGate)
            {
                if (!shutdownDrain.IsSealed && !mainTransition.IsActive && processUI != null)
                    SaveWindowRect(processUI);
            }
        }

        public void SetBusyUI(bool isBusy)
        {
            lock (uiGate)
            {
                if (!shutdownDrain.IsSealed && !mainTransition.IsActive && processUI != null)
                    QueueMainCommand(isBusy ? "LM SHOWBUSY" : "LM HIDEBUSY");
            }
        }

        public IntPtr HwndUI
        {
            get
            {
                lock (uiGate)
                    return shutdownDrain.IsSealed || mainTransition.IsActive
                        ? IntPtr.Zero : processUI?.MainWindowHandle ?? IntPtr.Zero;
            }
        }

        public bool IsVisibleUI => NativeMethods.IsWindowVisible(HwndUI);

        private void ShowUI(string startArgs, string wmArgs, bool allowDuringTransition = false)
        {
            lock (uiGate)
            {
                if (shutdownDrain.IsSealed || (mainTransition.IsActive && !allowDuringTransition))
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
                    // Never enter a modal dispatcher loop under uiGate.
                    QueueLaunchFailure(e);
                }
            }
        }

        private void QueueLaunchFailure(Exception error)
        {
            if (shutdownDrain.IsSealed)
                return;
            try
            {
                _ = Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
                {
                    if (shutdownDrain.IsSealed)
                        return;
                    try
                    {
                        _ = MessageBox.Show($"{Properties.Resources.LivelyExceptionGeneral}\nEXCEPTION:\n{error.Message}",
                            Properties.Resources.TextError, MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                    catch (Exception displayError) { Logger.Error(displayError, "UI launch error notification failed."); }
                }));
            }
            catch (Exception dispatchError) { Logger.Error(dispatchError, "UI launch error dispatch failed."); }
        }

        // All creation and release paths are serialized by uiGate. A child is
        // tracked and subscribed before registration; event delivery is enabled
        // after registration, or on a retained failed launch.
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
                child.Exited += Proc_UI_Exited;
                if (!watchdog.Add(child))
                    throw new InvalidOperationException("Could not register the owned UI process.");

                if (main)
                    mainCommands = new UiCommandQueue(child.StandardInput,
                        error => Logger.Error(error, "UI command stream failed."));

                child.EnableRaisingEvents = true;
                return child;
            }
            catch
            {
                if (started)
                {
                    if (!StopOwnedUi(child, 0, false))
                    {
                        Logger.Error("Failed to stop UI after launch/registration failure; retaining ownership.");
                        // Registration may have failed before events were enabled.
                        // Keep observing the original child, including late exit.
                        if (ownedUi.Contains(child))
                        {
                            try { child.EnableRaisingEvents = true; }
                            catch (Exception error) { Logger.Error(error, "Unable to enable retained UI exit observation."); }
                        }
                    }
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
                if (saveRect)
                    SaveWindowRect(child);
                return StopChild(child, gracefulTimeout) && ReleaseExitedUi(child);
            }
            catch (Exception e)
            {
                Logger.Error(e);
                return false;
            }
        }

        // The admitted main transition keeps the original Process object alive
        // through this wait; launch rollback and disposal retain their existing
        // synchronous fallback. No lookup by PID or process name.
        private static bool StopChild(Process child, int gracefulTimeout)
        {
            try
            {
                if (child.HasExited)
                    return true;
                if (gracefulTimeout > 0)
                {
                    try
                    {
                        if (child.Responding && child.CloseMainWindow() && child.WaitForExit(gracefulTimeout))
                            return true;
                    }
                    catch (Exception error) { Logger.Warn(error, "Graceful UI close failed."); }
                }

                if (child.HasExited)
                    return true;
                try { child.Kill(); }
                catch (InvalidOperationException) when (child.HasExited) { return true; }
                return child.WaitForExit(2000);
            }
            catch (Exception error)
            {
                Logger.Error(error, "UI process stop failed.");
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
                    writerReleases.Track(mainCommands.ReleaseAfterExit());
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
            // Process.HasExited and EnableRaisingEvents may invoke Exited
            // synchronously. Never dispose the Process within that call stack.
            _ = Task.Run(() =>
            {
                lock (uiGate)
                {
                    // The admitted stop uses this Process object outside the gate.
                    if (drainingOwnedUi || (mainTransition.IsActive && ReferenceEquals(processUI, child)))
                        return;
                    try { ReleaseExitedUi(child); }
                    catch (Exception error) { Logger.Error(error); }
                }
            });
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
                if (shutdownDrain.IsSealed || !ReferenceEquals(processUI, child) ||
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

        internal void SealForShutdown() => shutdownDrain.Seal();

        internal Task ShutdownAsync() => shutdownDrain.RunAsync();

        private async Task DrainOwnedUiAsync()
        {
            Task pending;
            lock (uiGate)
            {
                restoreTarget = null;
                StopMainCommands();
                pending = mainTransition.Completion;
            }

            // This runs on the worker, never synchronously waits on the
            // application dispatcher, and joins any admitted transition.
            await pending.ConfigureAwait(false);

            Process[] children;
            lock (uiGate)
            {
                children = ownedUi.Snapshot();
                drainingOwnedUi = true;
            }

            await UiShutdownDrain.DrainThenReleaseAsync(() =>
            {
                try
                {
                    UiShutdownDrain.DrainChildren(children,
                        child => { StopChild(child, 0); },
                        child =>
                        {
                            lock (uiGate)
                                return ReleaseExitedUi(child);
                        });
                }
                finally
                {
                    lock (uiGate)
                        drainingOwnedUi = false;
                }
            }, writerReleases.DrainAsync).ConfigureAwait(false);
        }

        protected virtual void Dispose(bool disposing)
        {
            SealForShutdown();
            if (!disposing)
                return;

            // Application shutdown already awaits this task before disposing
            // dependencies. Preserve direct synchronous disposal as fallback.
            try { ShutdownAsync().GetAwaiter().GetResult(); }
            catch (Exception error) { Logger.Error(error, "UI shutdown incomplete."); }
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
