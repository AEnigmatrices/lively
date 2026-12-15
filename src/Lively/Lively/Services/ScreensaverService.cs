using Lively.Common;
using Lively.Common.Helpers.Archive;
using Lively.Common.Factories;
using Lively.Common.Helpers;
using Lively.Common.Helpers.Pinvoke;
using Lively.Common.Helpers.Storage;
using Lively.Common.Services;
using Lively.Core.Display;
using Lively.Extensions;
using Lively.Models;
using Lively.Models.Enums;
using Lively.Views;
using Lively.Views.WindowMsg;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Timers;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Windows.Media.Control;
using Timer = System.Timers.Timer;

namespace Lively.Services
{
    public class ScreensaverService : IScreensaverService
    {
        public bool IsRunning => transitions.IsRunning;
        public ScreensaverApplyMode Mode => ScreensaverApplyMode.process;

        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
        private readonly ScreensaverWindowOwnership<Window> windows = new();
        private readonly ScreensaverWindowOwnership<Window> settingsPreviews = new();
        private readonly ScreensaverTransitionCoordinator transitions = new();
        private DateTime? startTime;

        private readonly IUserSettingsService userSettings;
        private readonly IDisplayManager displayManager;
        private readonly IWallpaperLibraryFactory wallpaperLibraryFactory;
        private readonly RawInputMsgWindow rawInput;

        public event EventHandler Stopped;

        public ScreensaverService(IUserSettingsService userSettings,
            RawInputMsgWindow rawInput,
            IDisplayManager displayManager,
            IWallpaperLibraryFactory wallpaperLibraryFactory)
        {
            this.userSettings = userSettings;
            this.displayManager = displayManager;
            this.rawInput = rawInput;
            this.wallpaperLibraryFactory = wallpaperLibraryFactory;

            displayManager.DisplayUpdated += DisplayManager_DisplayUpdated;
        }

        public Task StartAsync(bool isFadeIn) =>
            transitions.StartAsync(stopRequested =>
                Application.Current.Dispatcher.InvokeAsync<Task<bool>>(
                    () => StartCoreAsync(isFadeIn, stopRequested), DispatcherPriority.Normal).Task.Unwrap(),
                () => Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    StopInputListener();
                    CloseScreensavers();
                    startTime = null;
                }, DispatcherPriority.Normal).Task);

        private async Task<bool> StartCoreAsync(bool isFadeIn, Task stopRequested)
        {
            if (stopRequested.IsCompleted)
                return false;

            // Fade-in
            // Ref: https://github.com/rocksdanister/lively/issues/2736
            BlankWindow fadeInWindow = null;
            Exception startupFailure = null;
            try
            {
                if (isFadeIn)
                {
                    Logger.Info("Showing screensaver transition..");
                    var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    fadeInWindow = new BlankWindow(fadeInDuration: 10000, fadeOutDuration: 500, ownerControlsClose: true)
                    {
                        WindowStartupLocation = WindowStartupLocation.CenterScreen,
                        BorderThickness = new Thickness(0),
                        ShowInTaskbar = false,
                        ShowActivated = false,
                        Topmost = true
                    };
                    TrackWindow(fadeInWindow);
                    bool fadeClosed = false;
                    fadeInWindow.Closed += (s, e) =>
                    {
                        fadeClosed = true;
                        tcs.TrySetResult(false);
                    };
                    fadeInWindow.Loaded += (s, e) =>
                    {
                        try
                        {
                            fadeInWindow.NativeResize(displayManager.VirtualScreenBounds);
                            fadeInWindow.WindowStyle = WindowStyle.None;
                            fadeInWindow.ResizeMode = ResizeMode.NoResize;
                        }
                        catch (Exception error) { tcs.TrySetException(error); }
                    };
                    fadeInWindow.FadeInAnimationCompleted += (s, e) => tcs.TrySetResult(true);

                    void RawInput_UserInput(object sender, object e) => tcs.TrySetResult(false);
                    try
                    {
                        rawInput.MouseMoveRaw += RawInput_UserInput;
                        rawInput.MouseDownRaw += RawInput_UserInput;
                        rawInput.KeyboardClickRaw += RawInput_UserInput;
                        fadeInWindow.Show();
                        await Task.WhenAny(tcs.Task, stopRequested);
                        if (stopRequested.IsCompleted || !await tcs.Task || fadeClosed)
                            return false;
                    }
                    finally
                    {
                        rawInput.MouseMoveRaw -= RawInput_UserInput;
                        rawInput.MouseDownRaw -= RawInput_UserInput;
                        rawInput.KeyboardClickRaw -= RawInput_UserInput;
                    }
                }

                if (stopRequested.IsCompleted)
                    return false;

                startTime = DateTime.UtcNow;
                // Move cursor outside screen region.
                _ = NativeMethods.SetCursorPos(int.MaxValue, 0);
                Logger.Info("Starting screensaver..");
                // Once admitted, finish the load before allowing Stop to close
                // a preview whose player may still be initializing.
                await ShowScreensavers();
                StartInputListener();
                return true;
            }
            catch (Exception error)
            {
                startupFailure = error;
                throw;
            }
            finally
            {
                if (fadeInWindow != null)
                {
                    try
                    {
                        if (startupFailure == null)
                            await windows.CloseAsync(fadeInWindow, _ => fadeInWindow.CloseWithFadeAsync());
                        else
                            windows.Close(fadeInWindow, window => window.Close());
                    }
                    catch (Exception cleanup) when (startupFailure != null)
                    {
                        throw new ScreensaverWindowCleanupException(startupFailure, cleanup);
                    }
                }
            }
        }

        public Task StopAsync() =>
            transitions.StopAsync(wasRunning =>
                Application.Current.Dispatcher.InvokeAsync<Task>(
                    () => StopCoreAsync(wasRunning), DispatcherPriority.Normal).Task.Unwrap(),
                () => Application.Current.Dispatcher.InvokeAsync(
                    () =>
                    {
                        if (!transitions.IsSealed)
                            Stopped?.Invoke(this, EventArgs.Empty);
                    }, DispatcherPriority.Normal).Task);

        internal void SealForShutdown() => transitions.Seal();

        internal async Task ShutdownAsync()
        {
            Application.Current.Dispatcher.VerifyAccess();
            SealForShutdown();
            displayManager.DisplayUpdated -= DisplayManager_DisplayUpdated;
            // Settings previews belong to a distinct lifetime. Attempt their
            // closure even if an admitted full-screen transition cannot drain.
            await settingsPreviews.DrainWithAsync(window => window.Close(), async () =>
            {
                try { await StopAsync(); }
                finally { StopInputListener(); }
            });
        }

        private async Task StopCoreAsync(bool wasRunning)
        {
            Logger.Info("Stopping screensaver..");
            StopInputListener();

            // Lock screen only after a successfully started screensaver.
            var elapsed = DateTime.UtcNow - (startTime ?? DateTime.UtcNow);
            if (!transitions.IsSealed && wasRunning && userSettings.Settings.ScreensaverLockOnResume &&
                elapsed.TotalSeconds > userSettings.Settings.ScreensaverGracePeriod)
                await LockWorkstationAndWaitAsync(userSettings.Settings.ScreensaverLockWaitTimeout);

            CloseScreensavers();
            startTime = null;
        }

        private async Task StopFromEventAsync()
        {
            try { await StopAsync(); }
            catch (Exception error) { Logger.Error(error, "Screensaver stop failed."); }
        }

        private async void DisplayManager_DisplayUpdated(object sender, EventArgs e) =>
            await StopFromEventAsync();

        private async Task ShowScreensavers()
        {
            switch (Mode)
            {
                case ScreensaverApplyMode.process:
                    await ShowWindowAsScreensaver();
                    break;
                case ScreensaverApplyMode.dwmThumbnail:
                    ShowDwmThumbnailAsScreensaver();
                    break;
                default:
                    throw new NotImplementedException();
            }
        }

        private void CloseScreensavers() => windows.CloseAll(window => window.Close());

        private void TrackWindow(Window window, ScreensaverWindowOwnership<Window> ownership = null)
        {
            ownership ??= windows;
            ownership.Track(window);
            window.Closed += WindowClosed;

            void WindowClosed(object sender, EventArgs args)
            {
                window.Closed -= WindowClosed;
                ownership.ConfirmClosed(window);
            }
        }

        private async Task InitializeWindowAsync(Window window, Func<Task> initialize)
        {
            TrackWindow(window);
            await windows.InitializeAsync(window, initialize, item => item.Close());
        }

        private void InitializeWindow(Window window, Action initialize)
        {
            TrackWindow(window);
            windows.Initialize(window, initialize, item => item.Close());
        }

        private async Task ShowWindowAsScreensaver()
        {
            WallpaperArrangement arrangement = WallpaperArrangement.per;
            List<WallpaperLayoutModel> wallpaperLayout = null;
            switch (userSettings.Settings.ScreensaverType)
            {
                case ScreensaverType.wallpaper:
                    {
                        wallpaperLayout = userSettings.WallpaperLayout;
                        arrangement = userSettings.Settings.WallpaperArrangement;
                    }
                    break;
                case ScreensaverType.different:
                    {
                        try
                        {
                            // The frontend owns recovery writes; activation only
                            // reads a validated snapshot and never initializes files.
                            var storage = new ProtectedJsonStorage<List<ScreenSaverLayoutModel>>(Constants.CommonPaths.ScreenSaverLayoutPath);
                            var screensavers = storage.ReadForUse(() => new List<ScreenSaverLayoutModel>(), out var recovery);
                            if (recovery is not null)
                                Logger.Warn(recovery);
                            arrangement = userSettings.Settings.ScreensaverArragement;
                            wallpaperLayout = screensavers.Find(x => x.Layout == arrangement)?.Wallpapers;
                        }
                        catch (Exception ex) when (ex is not ScreensaverWindowCleanupException)
                        {
                            Logger.Error($"Failed to read Screensaver config file. | {ex}");
                        }
                    }
                    break;
                default:
                    throw new NotImplementedException();
            }

            if (wallpaperLayout is null || wallpaperLayout.Count == 0)
            {
                // Protect screen regardless wallpaper state.
                ShowBlankWindowAsScreensaver(displayManager.VirtualScreenBounds);
                return;
            }

            switch (arrangement)
            {
                case WallpaperArrangement.per:
                    {
                        foreach (var layout in wallpaperLayout)
                        {
                            try
                            {
                                var model = wallpaperLibraryFactory.CreateFromDirectory(WallpaperMetadataPolicy.RequireManagedEntry(layout.LivelyInfoPath));
                                var display = displayManager.DisplayMonitors.FirstOrDefault(x => x.Equals(layout.Display));
                                var volume = display?.IsPrimary == true ? userSettings.Settings.ScreensaverGlobalVolume : 0;
                                if (display is null)
                                    Logger.Info($"Screen missing, skipping screensaver {layout.LivelyInfoPath} | {layout.Display.DeviceName}");
                                else
                                {
                                    Logger.Info($"Starting screensaver {model.Title} | {model.LivelyInfoFolderPath} | {layout.Display.Bounds}");
                                    await ShowPreviewWindowAsScreensaver(model, display, volume);
                                }
                            }
                            catch (Exception ex) when (ex is not ScreensaverWindowCleanupException)
                            {
                                Logger.Info($"Failed to load Screensaver {layout.LivelyInfoPath} | {ex}");
                                // Protect screen regardless wallpaper state.
                                ShowBlankWindowAsScreensaver(layout.Display);
                            }
                        }
                        // Show black screen to protect display if no wallpaper.
                        foreach (var display in displayManager.DisplayMonitors.Where(x => !wallpaperLayout.Exists(y => y.Display.Equals(x))))
                            ShowBlankWindowAsScreensaver(display);
                    }
                    break;
                case WallpaperArrangement.span:
                    {       
                        try
                        {
                            var model = wallpaperLibraryFactory.CreateFromDirectory(WallpaperMetadataPolicy.RequireManagedEntry(wallpaperLayout.FirstOrDefault()?.LivelyInfoPath));
                            await ShowPreviewWindowAsScreensaver(model, displayManager.VirtualScreenBounds, userSettings.Settings.ScreensaverGlobalVolume);
                        }
                        catch (Exception ex) when (ex is not ScreensaverWindowCleanupException)
                        {
                            Logger.Info($"Failed to load Screensaver {wallpaperLayout.FirstOrDefault()?.LivelyInfoPath} | {ex}");
                            // Protect screen regardless wallpaper state.
                            ShowBlankWindowAsScreensaver(displayManager.VirtualScreenBounds);
                        }
                    }
                    break;
                case WallpaperArrangement.duplicate:
                    {
                        try
                        {
                            var model = wallpaperLibraryFactory.CreateFromDirectory(WallpaperMetadataPolicy.RequireManagedEntry(wallpaperLayout.FirstOrDefault()?.LivelyInfoPath));
                            foreach (var display in displayManager.DisplayMonitors)
                            {
                                await ShowPreviewWindowAsScreensaver(model, display, display.IsPrimary ? userSettings.Settings.ScreensaverGlobalVolume : 0);
                            }
                        }
                        catch (Exception ex) when (ex is not ScreensaverWindowCleanupException)
                        {
                            Logger.Info($"Failed to load Screensaver {wallpaperLayout.FirstOrDefault()?.LivelyInfoPath} | {ex}");
                            // Protect screen regardless wallpaper state.
                            ShowBlankWindowAsScreensaver(displayManager.VirtualScreenBounds);
                        }
                    }
                    break;
                default:
                    throw new NotImplementedException();
            }
        }

        private async Task ShowPreviewWindowAsScreensaver(LibraryModel model, DisplayMonitor display, int volume)
        {
            var window = new WallpaperPreview(
                model,
                display,
                userSettings.Settings.ScreensaverArragement,
                isAutoLoad: false)
            {
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                BorderThickness = new Thickness(0),
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                Topmost = true,
            };
            await InitializeWindowAsync(window, async () =>
            {
                window.Show();
                window.NativeMove(display.Bounds);
                window.WindowState = WindowState.Maximized;
                await window.LoadWallpaperForScreensaverAsync();
                window.SetWallpaperVolume(volume);
            });
        }

        private async Task ShowPreviewWindowAsScreensaver(LibraryModel model, Rectangle rect, int volume)
        {
            var window = new WallpaperPreview(model,
                displayManager.PrimaryDisplayMonitor,
                userSettings.Settings.ScreensaverArragement,
                isAutoLoad: false)
            {
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                BorderThickness = new Thickness(0),
                Topmost = true,
            };
            await InitializeWindowAsync(window, async () =>
            {
                window.Show();
                window.NativeResize(rect);
                window.WindowStyle = WindowStyle.None;
                window.ResizeMode = ResizeMode.NoResize;
                await window.LoadWallpaperForScreensaverAsync();
                window.SetWallpaperVolume(volume);
            });
        }

        private void ShowBlankWindowAsScreensaver(DisplayMonitor display)
        {
            var window = new BlankWindow
            {
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                BorderThickness = new Thickness(0),
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                Topmost = true,
            };
            InitializeWindow(window, () =>
            {
                window.Show();
                window.NativeMove(display.Bounds);
                window.WindowState = WindowState.Maximized;
            });
        }

        private void ShowBlankWindowAsScreensaver(Rectangle bounds)
        {
            var window = new BlankWindow
            {
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                BorderThickness = new Thickness(0),
                Topmost = true,
            };
            InitializeWindow(window, () =>
            {
                window.Show();
                window.NativeResize(bounds);
                window.WindowStyle = WindowStyle.None;
                window.ResizeMode = ResizeMode.NoResize;
            });
        }

        private void ShowDwmThumbnailAsScreensaver()
        {
            var progman = NativeMethods.FindWindow("Progman", null);
            _ = NativeMethods.GetWindowRect(progman, out NativeMethods.RECT prct);
            int width = prct.Right - prct.Left,
                height = prct.Bottom - prct.Top;

            var window = new DwmThumbnailWindow(progman, new Rectangle(0, 0, width, height), new Rectangle(prct.Left, prct.Top, width, height))
            {
                ResizeMode = ResizeMode.NoResize,
                WindowStyle = WindowStyle.None,
                Topmost = true,
                AutoSizeDwmWindow = true
            };
            InitializeWindow(window, window.Show);
        }

        /// <summary>
        /// Attaches screensaver preview to preview region. <br>
        /// (To be run in UI thread.)</br>
        /// </summary>
        /// <param name="hwnd"></param>
        public void CreatePreview(IntPtr hwnd)
        {
            Application.Current.Dispatcher.VerifyAccess();
            //Issue: Multiple display setup with diff dpi - making the window child affects DisplayMonitor offset values.
            if (transitions.IsSealed || transitions.HasActivity || displayManager.IsMultiScreen())
                return;

            //Verify if the hwnd is screensaver demo area.
            const int maxChars = 256;
            StringBuilder className = new StringBuilder(maxChars);
            if (NativeMethods.GetClassName(hwnd, className, maxChars) > 0)
            {
                string cName = className.ToString();
                if (!string.Equals(cName, "SSDemoParent", StringComparison.OrdinalIgnoreCase))
                {
                    Logger.Info("Skipping ss preview, wrong hwnd class {0}.", cName);
                    return;
                }
            }
            else
            {
                Logger.Info("Skipping ss preview, failed to get hwnd class.");
                return;
            }

            Logger.Info("Showing ss preview..");
            var preview = new ScreenSaverPreview
            {
                ShowActivated = false,
                ResizeMode = ResizeMode.NoResize,
                WindowStyle = WindowStyle.None,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -9999,
            };
            try
            {
                TrackWindow(preview, settingsPreviews);
                settingsPreviews.Initialize(preview, () =>
                {
                    preview.Show();
                    var previewHandle = new WindowInteropHelper(preview).Handle;
                    // Preserve the existing native parenting path. SetParent's
                    // previous-parent return value needs separate interop review.
                    WindowUtil.TrySetParent(previewHandle, hwnd);
                    NativeMethods.SetWindowLongPtr(new HandleRef(null, previewHandle),
                        (int)NativeMethods.GWL.GWL_STYLE,
                        new IntPtr(NativeMethods.GetWindowLong(previewHandle, (int)NativeMethods.GWL.GWL_STYLE) | NativeMethods.WindowStyles.WS_CHILD));
                    if (!NativeMethods.GetClientRect(hwnd, out NativeMethods.RECT prct))
                        throw new InvalidOperationException("Unable to read screensaver preview parent bounds.");
                    if (!NativeMethods.SetWindowPos(previewHandle, 1, 0, 0, prct.Right - prct.Left, prct.Bottom - prct.Top, 0x0010))
                        throw new InvalidOperationException("Unable to position screensaver settings preview.");
                }, window => window.Close());
            }
            catch (Exception error)
            {
                // This entry is queued by the command handler. Keep failures
                // observable without throwing from a detached dispatcher callback.
                Logger.Error(error, "Screensaver settings preview initialization failed.");
            }
        }

        private void StartInputListener()
        {
            rawInput.MouseMoveRaw += RawInputHook_MouseMoveRaw;
            rawInput.MouseDownRaw += RawInputHook_MouseDownRaw;
            rawInput.KeyboardClickRaw += RawInputHook_KeyboardClickRaw;
        }

        private void StopInputListener()
        {
            rawInput.MouseMoveRaw -= RawInputHook_MouseMoveRaw;
            rawInput.MouseDownRaw -= RawInputHook_MouseDownRaw;
            rawInput.KeyboardClickRaw -= RawInputHook_KeyboardClickRaw;
        }

        private async void RawInputHook_KeyboardClickRaw(object sender, KeyboardClickRawArgs e) => await StopFromEventAsync();

        private async void RawInputHook_MouseDownRaw(object sender, MouseClickRawArgs e) => await StopFromEventAsync();

        private async void RawInputHook_MouseMoveRaw(object sender, MouseRawArgs e) => await StopFromEventAsync();

        private static async Task LockWorkstationAndWaitAsync(double timeoutSeconds)
        {
            var lockTcs = new TaskCompletionSource<bool>();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
            using var _ = cts.Token.Register(() => lockTcs.TrySetResult(false));

            void SessionSwitchHandler(object s, SessionSwitchEventArgs e)
            {
                if (e.Reason == SessionSwitchReason.SessionLock)
                    lockTcs.TrySetResult(true);
            }
            SystemEvents.SessionSwitch += SessionSwitchHandler;

            try
            {
                // This method behaves async, ref: https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-lockworkstation
                LockWorkStationSafe();
                await lockTcs.Task;
            }
            catch (Win32Exception ex)
            {
                Logger.Error(ex);
            }
            finally
            {
                SystemEvents.SessionSwitch -= SessionSwitchHandler;
            }
        }

        private static void LockWorkStationSafe()
        {
            if (!NativeMethods.LockWorkStation())
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }
        }
    }
}
