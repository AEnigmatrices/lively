using Lively.Common;
using Lively.Common.Helpers.Archive;
using Lively.Common.Com;
using Lively.Common.Exceptions;
using Lively.Common.Extensions;
using Lively.Common.Factories;
using Lively.Common.Helpers;
using Lively.Common.Helpers.Pinvoke;
using Lively.Common.Helpers.Shell;
using Lively.Common.Services;
using Lively.Core.Display;
using Lively.Core.Suspend;
using Lively.Core.Watchdog;
using Lively.Extensions;
using Lively.Factories;
using Lively.Helpers;
using Lively.Models;
using Lively.Models.Enums;
using Lively.Models.Message;
using Lively.Views.WindowMsg;
using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using WinEventHook;

namespace Lively.Core
{
    public class WinDesktopCore : IDesktopCore
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
        private readonly SemaphoreSlim semaphoreSlimWallpaperLoadingLock = new(1, 1);
        // The mutation gate owns this list. Outside readers use the published snapshot.
        private readonly List<IWallpaper> wallpapers = new(2);
        private readonly WallpaperMembershipSnapshot<IWallpaper> publishedWallpapers = new();
        // Failed rollback is not an active wallpaper; retain ownership for retry.
        private readonly List<IWallpaper> pendingWallpaperCleanup = new();
        private readonly ConcurrentDictionary<IWallpaper, WallpaperActivationGate> activationGates =
            new(ReferenceEqualityComparer.Instance);
        public ReadOnlyCollection<IWallpaper> Wallpapers => publishedWallpapers.Current;

        // Only the mutation-gate owner publishes membership changes.
        private void PublishWallpaperMembership() => publishedWallpapers.Publish(wallpapers);
        private IntPtr workerW, progman, shellDLL_DefView, original_WorkerW;
        public IntPtr DesktopWorkerW => workerW;
        private readonly DesktopMutationLifetime mutationLifetime = new();
        private readonly DesktopEventLifetime desktopEvents = new((error, source) => Logger.Error(error, source));
        private readonly DesktopEventLifetime activationEffects = new((error, source) => Logger.Error(error, source));
        private readonly SessionUnlockRecovery unlockRecovery = new(error => Logger.Error(error, "Session unlock recovery failed."));
        private bool disposedValue => mutationLifetime.IsStopping;
        private bool isRaisedDesktopWithLayeredShellView;
        /// <summary>
        /// Set wallpaper as child of WorkerW.
        /// </summary>
        private readonly bool isWorkerWParent;
        private readonly List<WallpaperLayoutModel> wallpapersDisconnected = [];

        private readonly ExplorerRecoveryHistory explorerHistory = new(GetTaskbarExplorerPid());
        private readonly ExplorerRecoveryWarning explorerWarning;

        public event EventHandler<Exception> WallpaperError;
        public event EventHandler WallpaperChanged;
        public event EventHandler WallpaperReset;

        // Screensaver
        private readonly PeriodicWorkLoop<uint> screensaverIdleLoop;

        private readonly IUserSettingsService userSettings;
        private readonly IWallpaperPluginFactory wallpaperFactory;
        private readonly IWallpaperLibraryFactory wallpaperLibraryFactory;
        private readonly ITransparentTbService ttbService;
        private readonly IWatchdogService watchdog;
        private readonly IPlayback playback;
        private readonly IScreensaverService screensaver;
        private readonly RawInputMsgWindow rawInput;
        private readonly WndProcMsgWindow WndProc;
        private readonly IDisplayManager displayManager;
        private readonly WindowEventHook workerWHook;

        public WinDesktopCore(IUserSettingsService userSettings,
            IDisplayManager displayManager,
            ITransparentTbService ttbService,
            IPlayback playback,
            IScreensaverService screensaver,
            IWatchdogService watchdog,
            RawInputMsgWindow rawInput,
            WndProcMsgWindow wndProc,
            //IScreensaverService screensaver,
            IWallpaperPluginFactory wallpaperFactory,
            IWallpaperLibraryFactory wallpaperLibraryFactory)
        {
            this.userSettings = userSettings;
            this.displayManager = displayManager;
            this.ttbService = ttbService;
            this.watchdog = watchdog;
            this.playback = playback;
            this.rawInput = rawInput;
            this.WndProc = wndProc;
            this.screensaver = screensaver;
            this.wallpaperFactory = wallpaperFactory;
            this.wallpaperLibraryFactory = wallpaperLibraryFactory;
            explorerWarning = new ExplorerRecoveryWarning(desktopEvents);
            screensaverIdleLoop = new PeriodicWorkLoop<uint>(TimeSpan.FromSeconds(30),
                CheckScreensaverIdleAsync, error => Logger.Error(error, "Screensaver idle check failed."));

            if (App.IsExclusiveScreensaverMode)
                return;

            if (SystemParameters.HighContrast)
                Logger.Warn("Highcontrast mode detected, some functionalities may not work properly.");

            // Set user preference for wallpaper layering.
            isWorkerWParent = userSettings.Settings.IsWorkerWParent;

            SystemEvents.SessionSwitch += SystemEvents_SessionSwitch;
            this.displayManager.DisplayUpdated += DisplaySettingsChanged_Hwnd;
            this.WndProc.TaskbarCreated += WndProc_TaskbarCreated;
            this.WallpaperChanged += SetupDesktop_WallpaperChanged;
            this.playback.WallpaperControlChanged += Playback_WallpaperControlChanged;
            this.rawInput.MouseMoveRaw += RawInput_MouseMoveRaw;
            this.rawInput.MouseDownRaw += RawInput_MouseDownRaw;
            this.rawInput.MouseUpRaw += RawInput_MouseUpRaw;
            this.rawInput.KeyboardClickRaw += RawInput_KeyboardClickRaw;

            // Initialize desktop and update handles.
            SetupDesktopLayer();

            try
            {
                if (workerW != IntPtr.Zero)
                {
                    Logger.Info("Hooking WorkerW events..");
                    var dwThreadId = NativeMethods.GetWindowThreadProcessId(workerW, out int dwProcessId);
                    workerWHook = new WindowEventHook(WindowEvent.EVENT_OBJECT_DESTROY);
                    workerWHook.HookToThread(dwThreadId);
                    workerWHook.EventReceived += WorkerWHook_EventReceived;
                }
                else
                {
                    Logger.Error("Failed to initialize Core, WorkerW is NULL");
                }
            }
            catch (Exception ex)
            {
                Logger.Error($"WorkerW hook failed: {ex.Message}");
            }

            // Screensaver
            if (userSettings.Settings.ScreensaverIdleDelay != ScreensaverIdleTime.none)
                StartScreensaverIdleTimer(userSettings.Settings.ScreensaverIdleDelay.ToMilliseconds());
        }

        private void SetupDesktopLayer()
        {
            Logger.Info($"Initializing WorkerW");

            // Re-discover the shell windows rather than retaining a destroyed
            // WorkerW or DefView when enumeration finds no replacement.
            workerW = IntPtr.Zero;
            shellDLL_DefView = IntPtr.Zero;
            progman = DesktopUtil.GetProgman();

            /*
            Microsoft:
            As Windows evolves to help deliver the best customer experiences, we have changed how the 
            Background renders in Windows to enable new scenarios such as HDR Backgrounds as announced 
            in Windows Insider.

            When the desktop is split out from the list view window (aka the "raised desktop") we no 
            longer create multiple top-level HWNDs to support this scenario. Instead, the top-level 
            "Progman" window is now created with WS_EX_NOREDIRECTIONBITMAP (so there is no GDI content 
            for that window at all) and the shell DefView child window is a WS_EX_LAYERED child window. 
            When the desktop is raised, we create a child WorkerW window that is z-ordered under the 
            DefView that will render the wallpaper. The DefView window will draw mostly transparent with 
            just the icons and text.

            If your application forces the "raised desktop" state, it will now need to create its own 
            WS_EX_LAYERED child HWND that is z-ordered under the DefView window but above the WorkerW 
            window. This window should likely be a SetLayeredWindowAttributes(bAlpha=0xFF) window so 
            that you can do DX blt presents to it and not suffer performance issues.
            */
            isRaisedDesktopWithLayeredShellView = WindowUtil.HasExtendedStyle(progman, NativeMethods.WindowStyles.WS_EX_NOREDIRECTIONBITMAP);
            if (isRaisedDesktopWithLayeredShellView)
                Logger.Info($"Raised desktop with layered ShellView detected.");

            // Send 0x052C to Progman. This message directs Progman to spawn a 
            // WorkerW behind the desktop icons. If it is already there, nothing 
            // happens.
            NativeMethods.SendMessageTimeout(progman,
                                   0x052C,
                                   new IntPtr(0xD),
                                   new IntPtr(0x1),
                                   NativeMethods.SendMessageTimeoutFlags.SMTO_NORMAL,
                                   1000,
                                   out _);

            // Spy++ output
            // .....
            // 0x00010190 "" WorkerW
            //   ...
            //   0x000100EE "" SHELLDLL_DefView
            //     0x000100F0 "FolderView" SysListView32
            // 0x00100B8A "" WorkerW       <-- This is the WorkerW instance we are after!
            // 0x000100EC "Program Manager" Progman
            // We enumerate all Windows, until we find one, that has the SHELLDLL_DefView 
            // as a child. 
            // If we found that window, we take its next sibling and assign it to workerw.
            NativeMethods.EnumWindows(new NativeMethods.EnumWindowsProc((tophandle, topparamhandle) =>
            {
                IntPtr p = NativeMethods.FindWindowEx(tophandle,
                                            IntPtr.Zero,
                                            "SHELLDLL_DefView",
                                            IntPtr.Zero);

                if (p != IntPtr.Zero)
                {
                    // Gets the WorkerW Window after the current one.
                    workerW = NativeMethods.FindWindowEx(IntPtr.Zero,
                                                    tophandle,
                                                    "WorkerW",
                                                    IntPtr.Zero);
                    shellDLL_DefView = p;
                }

                return true;
            }), IntPtr.Zero);

            if (isRaisedDesktopWithLayeredShellView)
            {
                // Spy++ output
                // 0x000100EC "Program Manager" Progman
                //   0x000100EE "" SHELLDLL_DefView
                //     0x000100F0 "FolderView" SysListView32
                //   0x00100B8A "" WorkerW       <-- This is the WorkerW instance we are after!
                workerW = NativeMethods.FindWindowEx(progman,
                                                IntPtr.Zero,
                                                "WorkerW",
                                                IntPtr.Zero);
            }

            if (IsWindows7)
            {
                // This should fix the wallpaper disappearing issue.
                if (!workerW.Equals(progman))
                    NativeMethods.ShowWindow(workerW, (uint)0);

                // WorkerW is assumed as progman here.
                workerW = progman;
            }

            // For checking if desktop foreground.
            original_WorkerW = DesktopUtil.GetDesktopWorkerW();

            Logger.Info($"WorkerW initialized {workerW}");
            WallpaperReset?.Invoke(this, EventArgs.Empty);
        }

        private void WorkerWHook_EventReceived(object sender, WinEventHookEventArgs e)
        {
            if (disposedValue || e.EventType != WindowEvent.EVENT_OBJECT_DESTROY ||
                e.WindowHandle == IntPtr.Zero || e.WindowHandle != workerW)
                return;

            var destroyedWorker = e.WindowHandle;
            // A replacement or reset may complete before this event acquires
            // the mutation gate. Do not recover a stale WorkerW notification.
            desktopEvents.TryRun("WorkerW recovery failed.", token =>
                DesktopMutationSequence.RunIfAsync(semaphoreSlimWallpaperLoadingLock,
                    () => !disposedValue && destroyedWorker == workerW,
                    RecoverDestroyedWorkerCoreAsync, token));
        }
        // Caller owns the desktop mutation gate.
        private async Task RecoverDestroyedWorkerCoreAsync()
        {
            Logger.Error("WorkerW destroyed.");
            if (isRaisedDesktopWithLayeredShellView && !isWorkerWParent)
            {
                SetupDesktopLayer();
                if (disposedValue)
                    return;

                var windowFlags = (int)(NativeMethods.SetWindowPosFlags.SWP_NOMOVE |
                    NativeMethods.SetWindowPosFlags.SWP_NOSIZE |
                    NativeMethods.SetWindowPosFlags.SWP_NOACTIVATE);

                // Keep existing windows if the raised desktop still owns them.
                // If the shell changed or any placement failed, rebuild instead.
                var recovered = isRaisedDesktopWithLayeredShellView &&
                    workerW != IntPtr.Zero && NativeMethods.IsWindow(workerW) &&
                    shellDLL_DefView != IntPtr.Zero && NativeMethods.IsWindow(shellDLL_DefView);
                if (recovered)
                {
                    foreach (var item in wallpapers)
                    {
                        if (!IsWallpaperAttached(item) ||
                            !NativeMethods.SetWindowPos(item.Handle,
                                (int)shellDLL_DefView, 0, 0, 0, 0, windowFlags))
                        {
                            recovered = false;
                            break;
                        }
                    }
                }

                if (recovered)
                {
                    EnsureWorkerWZOrder();
                    return;
                }

                Logger.Warn("Raised-desktop recovery incomplete; resetting wallpapers.");
            }

            await ResetWallpaperCoreAsync();
        }

        /// <summary>
        /// Sets the given wallpaper based on layout usersettings.
        /// </summary>
        public Task SetWallpaperAsync(LibraryModel wallpaper, DisplayMonitor display)
        {
            return DesktopMutationSequence.RunAsync(semaphoreSlimWallpaperLoadingLock,
                () => SetWallpaperCoreAsync(wallpaper, display));
        }

        // Caller owns the wallpaper-loading semaphore. Do not reenter the public wrapper.
        private async Task<bool> SetWallpaperCoreAsync(LibraryModel wallpaper, DisplayMonitor display, bool fireEvent = true)
        {
            if (disposedValue || display == null)
                return false;
            Logger.Info($"Setting wallpaper: {wallpaper.Title} | {wallpaper.FilePath}");

            // Verify file exists if outside wallpaper install folder
            var fileExists = !wallpaper.LivelyInfo.IsAbsolutePath || wallpaper.LivelyInfo.Type.IsOnlineWallpaper() || File.Exists(wallpaper.FilePath);
            if (!fileExists)
            {
                Logger.Info($"Skipping wallpaper, file {wallpaper.LivelyInfo.FileName} not found.");
                WallpaperError?.Invoke(this, new WallpaperNotFoundException($"{Properties.Resources.TextFileNotFound}\n{wallpaper.LivelyInfo.FileName}"));
                if (fireEvent && !disposedValue)
                    WallpaperChanged?.Invoke(this, EventArgs.Empty);
                return false;
            }

            try
            {
                await WallpaperAttachmentTransaction.RetryCleanupAsync(pendingWallpaperCleanup, DisposeStagedWallpaperAsync);
                var arrangement = userSettings.Settings.WallpaperArrangement;
                DisplayMonitor[] targets;
                switch (arrangement)
                {
                    case WallpaperArrangement.per:
                        // Retain close-first behavior for shared WebView2 user data.
                        await CloseWallpapersCoreAsync(x => x.Screen.Equals(display), false);
                        targets = new[] { display };
                        break;
                    case WallpaperArrangement.span:
                        await CloseAllWallpapersCoreAsync(false);
                        targets = new[] { display };
                        break;
                    case WallpaperArrangement.duplicate:
                        await CloseAllWallpapersCoreAsync(false);
                        targets = displayManager.DisplayMonitors.ToArray();
                        break;
                    default:
                        targets = Array.Empty<DisplayMonitor>();
                        break;
                }

                if (disposedValue)
                    return false;

                var committed = await WallpaperAttachmentTransaction.RunAsync(targets,
                    item =>
                    {
                        ObjectDisposedException.ThrowIf(disposedValue, this);
                        return wallpaperFactory.CreateWallpaper(wallpaper, item, arrangement);
                    },
                    async candidate =>
                    {
                        if (!activationGates.TryAdd(candidate, new WallpaperActivationGate()))
                            throw new InvalidOperationException("Wallpaper activation is already registered.");
                        candidate.Exited += Wallpaper_Exited;
                        candidate.Loaded += Wallpaper_Loaded;
                        await candidate.ShowAsync();
                        if (candidate.IsExited || candidate.Handle == IntPtr.Zero ||
                            !NativeMethods.IsWindow(candidate.Handle))
                            throw new InvalidOperationException("Wallpaper window is not available for desktop attachment.");

                        var attached = arrangement == WallpaperArrangement.span
                            ? TrySetWallpaperSpanScreen(candidate.Handle)
                            : TrySetWallpaperPerScreen(candidate.Handle, candidate.Screen);
                        if (!attached)
                            throw new InvalidOperationException("Failed to attach wallpaper to the desktop.");

                        // Reload in case page does not handle resize event.
                        if (candidate.Category.IsWebWallpaper())
                            candidate.SetPlaybackPos(0, PlaybackPosType.absolutePercent);
                    },
                    staged =>
                    {
                        if (arrangement != WallpaperArrangement.duplicate)
                            return;

                        // Synchronize the new group only, before publishing it.
                        foreach (var item in staged)
                        {
                            if (!item.Screen.IsPrimary)
                            {
                                Logger.Info($"Disabling audio track on screen {item.Screen.DeviceName} (duplicate.)");
                                item.SetMute(true);
                            }
                            item.SetPlaybackPos(0, PlaybackPosType.absolutePercent);
                        }
                    },
                    IsWallpaperAttached, wallpapers, pendingWallpaperCleanup, DisposeStagedWallpaperAsync);

                // Publish the whole committed arrangement before activation callbacks.
                PublishWallpaperMembership();

                // AddRange has completed for the entire arrangement. Loaded may have
                // arrived during preparation, or may arrive later on a player callback.
                foreach (var candidate in committed)
                {
                    if (activationGates.TryGetValue(candidate, out var activation) && activation.Commit())
                        ScheduleWallpaperActivation(candidate, activation);
                }

                // A successful explicit selection supersedes any older restore
                // intent for this display, including failed reconnect attempts.
                if (committed.Count > 0 && arrangement == WallpaperArrangement.per)
                    wallpapersDisconnected.RemoveAll(x => x.Display != null && x.Display.Equals(display));

                return committed.Count > 0;
            }
            catch (WallpaperPluginFactory.MsixNotAllowedException ex1)
            {
                Logger.Error(ex1);
                WallpaperError?.Invoke(this, new WallpaperPluginNotFoundException(ex1.Message));
            }
            catch (Win32Exception ex2)
            {
                Logger.Error(ex2);
                if (ex2.NativeErrorCode == 2) //ERROR_FILE_NOT_FOUND
                    WallpaperError?.Invoke(this, new WallpaperPluginNotFoundException(ex2.Message));
                else
                    WallpaperError?.Invoke(this, ex2);
            }
            catch (Exception ex3)
            {
                Logger.Error(ex3);
                WallpaperError?.Invoke(this, ex3);
            }
            finally
            {
                // Publish the collection only after commit or rollback.
                if (fireEvent && !disposedValue)
                    WallpaperChanged?.Invoke(this, EventArgs.Empty);
            }
            return false;
        }

        private void DisposeStagedWallpaper(IWallpaper wallpaper)
        {
            RetireWallpaperActivation(wallpaper);
            wallpaper.Exited -= Wallpaper_Exited;
            wallpaper.Dispose();
        }

        private Task DisposeStagedWallpaperAsync(IWallpaper wallpaper)
        {
            // Only the blocking process-backed disposal runs on a worker. Retire
            // callbacks first, and leave collection changes on the mutation caller.
            RetireWallpaperActivation(wallpaper);
            wallpaper.Exited -= Wallpaper_Exited;
            return WallpaperRemoval.RunAsync(wallpaper is IProcessBackedWallpaper, wallpaper.Dispose);
        }

        private IntPtr ExpectedDesktopParent =>
            IsWindows7 || (isRaisedDesktopWithLayeredShellView && !isWorkerWParent) ? progman : workerW;

        private bool IsWallpaperAttached(IWallpaper wallpaper)
        {
            var parent = ExpectedDesktopParent;
            return !disposedValue && !wallpaper.IsExited && HasDesktopParent(wallpaper.Handle, parent);
        }

        private static bool HasDesktopParent(IntPtr handle, IntPtr parent) =>
            handle != IntPtr.Zero && parent != IntPtr.Zero &&
            NativeMethods.IsWindow(handle) && NativeMethods.IsWindow(parent) &&
            NativeMethods.GetAncestor(handle, NativeMethods.GetAncestorFlags.GetParent) == parent;

        private static bool TrySetDesktopParent(IntPtr handle, IntPtr parent)
        {
            if (handle == IntPtr.Zero || parent == IntPtr.Zero ||
                !NativeMethods.IsWindow(handle) || !NativeMethods.IsWindow(parent))
                return false;

            // SetParent returns the previous parent, which can legitimately be zero.
            // Verify the actual resulting parent instead of treating zero as failure.
            _ = NativeMethods.SetParent(handle, parent);
            return HasDesktopParent(handle, parent);
        }

        private void Wallpaper_Loaded(object sender, EventArgs e)
        {
            if (!disposedValue && sender is IWallpaper wallpaper && wallpaper.IsLoaded && !wallpaper.IsExited &&
                activationGates.TryGetValue(wallpaper, out var activation) && activation.MarkLoaded())
                ScheduleWallpaperActivation(wallpaper, activation);
        }

        private void RetireWallpaperActivation(IWallpaper wallpaper)
        {
            if (activationGates.TryGetValue(wallpaper, out var activation))
            {
                activation.Retire();
                activationGates.TryRemove(wallpaper, out _);
            }
            wallpaper.Loaded -= Wallpaper_Loaded;
        }

        private void Wallpaper_Exited(object sender, EventArgs e)
        {
            if (sender is not IWallpaper wallpaper)
                return;

            // Retire synchronously: process shutdown must not wait for a
            // refresh callback that may need the desktop mutation gate.
            RetireWallpaperActivation(wallpaper);
            wallpaper.Exited -= Wallpaper_Exited;
            if (disposedValue)
                return;

            desktopEvents.TryRun("Wallpaper exit refresh failed.", token =>
                mutationLifetime.RefreshExitedAsync(semaphoreSlimWallpaperLoadingLock,
                    wallpapers, wallpaper, RefreshDesktop, token));
        }
        private bool CanApplyWallpaperActivation(IWallpaper wallpaper, WallpaperActivationGate activation) =>
            !disposedValue && activation.IsActive && wallpaper.IsLoaded && IsWallpaperAttached(wallpaper);

        private void ScheduleWallpaperActivation(IWallpaper wallpaper, WallpaperActivationGate activation)
        {
            // Best-effort post-commit effects retain their own completion.
            // Never await them from the attachment or player-removal path.
            activationEffects.TryRun("Wallpaper activation callback failed.", token =>
                CanApplyWallpaperActivation(wallpaper, activation)
                    ? SetDesktopPictureOrLockscreen(wallpaper, activation, token)
                    : Task.CompletedTask);
        }

        private bool ShouldApplyWallpaperAccent(IWallpaper wallpaper) =>
            (userSettings.Settings.SystemTaskbarTheme == TaskbarTheme.wallpaper ||
             userSettings.Settings.SystemTaskbarTheme == TaskbarTheme.wallpaperFluent) &&
            (!displayManager.IsMultiScreen() || userSettings.Settings.WallpaperArrangement == WallpaperArrangement.span ||
             wallpaper.Screen.IsPrimary);

        private async Task SetDesktopPictureOrLockscreen(IWallpaper wallpaper, WallpaperActivationGate activation,
            CancellationToken cancellationToken)
        {
            var thumbRequiredAvgColor = ShouldApplyWallpaperAccent(wallpaper);
            if (!userSettings.Settings.DesktopAutoWallpaper && !thumbRequiredAvgColor)
                return;

            // Screenshot IPC and image processing do not own the desktop mutation
            // gate. A close/reset must be able to retire the wallpaper while they run.
            var resolvedScreenshotDir = PackageUtil.ValidateAndResolvePath(Constants.CommonPaths.ScreenshotDir);
            var imgPath = Path.Combine(resolvedScreenshotDir, Path.GetRandomFileName() + ".jpg");
            cancellationToken.ThrowIfCancellationRequested();
            // The existing capture API is not cancellable. Own its actual task;
            // a caller deadline must not pretend the capture has completed.
            await wallpaper.ScreenCapture(imgPath);
            cancellationToken.ThrowIfCancellationRequested();
            if (!CanApplyWallpaperActivation(wallpaper, activation))
                return;

            System.Drawing.Color? color = null;
            if (thumbRequiredAvgColor)
            {
                try
                {
                    color = await Task.Run(() => ttbService.GetAverageColor(imgPath), cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (Exception error)
                {
                    Logger.Error(error, "Failed to calculate taskbar accent.");
                }
            }

            // The original Loaded/Commit caller never awaits this callback under
            // the mutation gate. Recheck relevance after waiting for that gate.
            cancellationToken.ThrowIfCancellationRequested();
            if (!CanApplyWallpaperActivation(wallpaper, activation))
                return;
            await activation.ApplyIfCurrentAsync(semaphoreSlimWallpaperLoadingLock,
                () => CanApplyWallpaperActivation(wallpaper, activation),
                () =>
                {
                    if (color.HasValue && ShouldApplyWallpaperAccent(wallpaper))
                    {
                        try
                        {
                            ttbService.SetAccentColor(color.Value);
                        }
                        catch (Exception error)
                        {
                            Logger.Error(error, "Failed to set taskbar accent.");
                        }
                    }

                    // Recheck after the accent update; natural exit or disposal
                    // can still retire the activation outside the mutation gate.
                    if (!userSettings.Settings.DesktopAutoWallpaper ||
                        !CanApplyWallpaperActivation(wallpaper, activation))
                        return;

                    var desktop = (IDesktopWallpaper)new DesktopWallpaperClass();
                    var scaler = userSettings.Settings.WallpaperScaling switch
                    {
                        WallpaperScaler.none => DesktopWallpaperPosition.Center,
                        WallpaperScaler.fill => DesktopWallpaperPosition.Stretch,
                        WallpaperScaler.uniform => DesktopWallpaperPosition.Fit,
                        _ => DesktopWallpaperPosition.Fill,
                    };
                    var span = userSettings.Settings.WallpaperArrangement == WallpaperArrangement.span;
                    desktop.SetPosition(span ? DesktopWallpaperPosition.Span : scaler);
                    if (CanApplyWallpaperActivation(wallpaper, activation))
                        desktop.SetWallpaper(span ? null : wallpaper.Screen.DeviceId, imgPath);
                }, cancellationToken);
        }

        /// <summary>
        /// Calculates the position of window w.r.t parent workerw handle & sets it as child window to it.
        /// </summary>
        /// <param name="handle">window handle of process to add as wallpaper</param>
        /// <param name="display">displaystring of display to sent wp to.</param>
        private bool TrySetWallpaperPerScreen(IntPtr handle, DisplayMonitor targetDisplay)
        {
            Logger.Info($"Sending wallpaper(Screen): {targetDisplay.DeviceName} | {targetDisplay.Bounds}");

            var prct = new NativeMethods.RECT();
            //Position the wp fullscreen to corresponding display.
            if (!NativeMethods.SetWindowPos(
                handle,
                1,
                targetDisplay.Bounds.X,
                targetDisplay.Bounds.Y,
                (targetDisplay.Bounds.Width),
                (targetDisplay.Bounds.Height),
                (int)NativeMethods.SetWindowPosFlags.SWP_NOACTIVATE))
            {
                Logger.Info(LogUtil.GetWin32Error("Failed to set perscreen wallpaper(1)"));
                return false;
            }

            NativeMethods.MapWindowPoints(handle, workerW, ref prct, 2);
            if (!TryAttachToDesktop(handle))
                return false;

            //Position the wp window relative to the new parent window(workerw).
            if (!NativeMethods.SetWindowPos(handle,
                1,
                prct.Left,
                prct.Top,
                (targetDisplay.Bounds.Width),
                (targetDisplay.Bounds.Height),
                (int)(NativeMethods.SetWindowPosFlags.SWP_NOACTIVATE | NativeMethods.SetWindowPosFlags.SWP_NOZORDER)))
            {
                Logger.Info(LogUtil.GetWin32Error("Failed to set perscreen wallpaper(2)"));
                return false;
            }
            RefreshDesktop();
            return HasDesktopParent(handle, ExpectedDesktopParent);
        }

        /// <summary>
        /// Spans wp across all screens.
        /// </summary>
        private bool TrySetWallpaperSpanScreen(IntPtr handle)
        {
            //get spawned workerw rectangle data.
            if (NativeMethods.GetWindowRect(workerW, out NativeMethods.RECT prct) == 0)
                return false;
            if (!TryAttachToDesktop(handle))
                return false;

            //fill wp into the whole workerw area.
            Logger.Info($"Sending wallpaper(Span): ({prct.Left}, {prct.Top}, {prct.Right - prct.Left}, {prct.Bottom - prct.Top}).");
            if (!NativeMethods.SetWindowPos(handle,
                                            1,
                                            0,
                                            0,
                                            prct.Right - prct.Left,
                                            prct.Bottom - prct.Top,
                                            (int)(NativeMethods.SetWindowPosFlags.SWP_NOACTIVATE | NativeMethods.SetWindowPosFlags.SWP_NOZORDER)))
            {
                Logger.Info(LogUtil.GetWin32Error("Failed to set span wallpaper"));
                return false;
            }
            RefreshDesktop();
            return HasDesktopParent(handle, ExpectedDesktopParent);
        }

        /// <summary>
        /// Reset workerw.
        /// </summary>
        public Task ResetWallpaperAsync() =>
            DesktopMutationSequence.RunAsync(semaphoreSlimWallpaperLoadingLock, ResetWallpaperCoreAsync);

        // Caller owns the desktop mutation gate.
        private async Task ResetWallpaperCoreAsync()
        {
            if (disposedValue)
                return;
            Logger.Info("Restarting wallpaper service..");
            var originalWallpapers = wallpapers.ToList();
            var duplicate = userSettings.Settings.WallpaperArrangement == WallpaperArrangement.duplicate;
            await CloseAllWallpapersCoreAsync(false);
            if (disposedValue)
                return;

            SetupDesktopLayer();
            if (workerW == IntPtr.Zero || !NativeMethods.IsWindow(workerW))
            {
                Logger.Info("Retry creating WorkerW after delay..");
                await Task.Delay(500);
                if (disposedValue)
                    return;
                SetupDesktopLayer();
            }

            // The reset already owns the gate. Await the lock-held operation
            // rather than queueing public SetWallpaperAsync calls behind it.
            await DesktopMutationSequence.RestoreAsync(originalWallpapers, duplicate,
                item => SetWallpaperCoreAsync(item.Model, item.Screen));
        }

        public Task RestartWallpaper() => RestartWallpaperCoreAsync(_ => true, all: true);

        public Task RestartWallpaper(DisplayMonitor display) =>
            RestartWallpaperCoreAsync(x => x.Screen.Equals(display), all: false);

        private Task RestartWallpaperCoreAsync(Predicate<IWallpaper> matches, bool all)
        {
            return DesktopMutationSequence.RunAsync(semaphoreSlimWallpaperLoadingLock, async () =>
            {
                if (disposedValue)
                    return;

                var originalWallpapers = wallpapers.FindAll(matches);
                var duplicate = userSettings.Settings.WallpaperArrangement == WallpaperArrangement.duplicate;
                if (all)
                    await CloseAllWallpapersCoreAsync(false);
                else
                    await CloseWallpapersCoreAsync(matches, false);

                if (!disposedValue)
                    await DesktopMutationSequence.RestoreAsync(originalWallpapers, duplicate,
                        item => SetWallpaperCoreAsync(item.Model, item.Screen));
            });
        }

        private void SetupDesktop_WallpaperChanged(object sender, EventArgs e)
        {
            SaveWallpaperLayout();
        }

        readonly object layoutWriteLock = new object();
        private void SaveWallpaperLayout()
        {
            lock (layoutWriteLock)
            {
                userSettings.WallpaperLayout.Clear();
                wallpapers.ForEach(wallpaper =>
                {
                    userSettings.WallpaperLayout.Add(new WallpaperLayoutModel(
                            (DisplayMonitor)wallpaper.Screen,
                            wallpaper.Model.LivelyInfoFolderPath));
                });
                if (userSettings.Settings.WallpaperArrangement == WallpaperArrangement.per)
                {
                    userSettings.WallpaperLayout.AddRange(wallpapersDisconnected);
                }
                /*
                layout.AddRange(wallpapersDisconnected.Except(wallpapersDisconnected.FindAll(
                    layout => Wallpapers.FirstOrDefault(wp => ScreenHelper.ScreenCompare(layout.LivelyScreen, wp.GetScreen(), DisplayIdentificationMode.deviceId)) != null)));
                */
                try
                {
                    userSettings.Save<List<WallpaperLayoutModel>>();
                }
                catch (Exception e)
                {
                    Logger.Error(e.ToString());
                }
            }
        }

        private void DisplaySettingsChanged_Hwnd(object sender, EventArgs e)
        {
            if (disposedValue)
                return;
            desktopEvents.TryRun("Display change mutation failed.", token =>
                DesktopMutationSequence.RunAsync(semaphoreSlimWallpaperLoadingLock, async () =>
                {
                    if (disposedValue)
                        return;
                    using (playback.DeferPlayback())
                    {
                        try
                        {
                            Logger.Info("Display settings changed, screen(s):");
                            displayManager.DisplayMonitors.ToList().ForEach(x => Logger.Info(x.DeviceName + " " + x.Bounds));
                            await RefreshWallpaperCoreAsync();
                            if (disposedValue)
                                return;
                            await RestoreDisconnectedWallpapersCoreAsync();
                            if (!disposedValue)
                                EnsureWorkerWZOrder();
                        }
                        finally
                        {
                            // Save once after the actual cleanup and restore attempts.
                            if (!disposedValue)
                                WallpaperChanged?.Invoke(this, EventArgs.Empty);
                        }
                    }
                }, token));
        }

        // Caller owns the mutation gate. Preserve immediate disposal policy for
        // disconnected displays rather than issuing a new graceful close request.
        private async Task RefreshWallpaperCoreAsync()
        {
            var allScreens = displayManager.DisplayMonitors.ToList();
            var orphanWallpapers = wallpapers.FindAll(wallpaper =>
                !allScreens.Any(screen => wallpaper.Screen.Equals(screen)));

            userSettings.Settings.SelectedDisplay =
                allScreens.Find(x => userSettings.Settings.SelectedDisplay?.Equals(x) == true) ??
                displayManager.PrimaryDisplayMonitor;
            userSettings.Save<SettingsModel>();

            var arrangement = userSettings.Settings.WallpaperArrangement;
            if (arrangement == WallpaperArrangement.per || arrangement == WallpaperArrangement.duplicate)
            {
                try
                {
                    await WallpaperRemoval.RemoveActiveAsync(wallpapers, orphanWallpapers,
                        RetireWallpaperActivation, async item =>
                        {
                            Logger.Info($"Disconnected Screen: {item.Screen.DeviceName} {item.Screen.Bounds}");
                            await WallpaperRemoval.RunAsync(item is IProcessBackedWallpaper, item.Dispose);
                            item.Exited -= Wallpaper_Exited;
                        });
                }
                catch (Exception error)
                {
                    Logger.Error(error, "Disconnected wallpaper removal failed.");
                }
                finally
                {
                    PublishWallpaperMembership();
                    if (arrangement == WallpaperArrangement.per)
                    {
                        // Successful removals become restore intents. A failed
                        // removal remains active/owned and must not be saved twice.
                        foreach (var item in orphanWallpapers)
                        {
                            if (!wallpapers.Contains(item))
                                RememberDisconnectedWallpaper(new WallpaperLayoutModel(item.Screen, item.Model.LivelyInfoFolderPath));
                        }
                    }
                }
            }

            if (!disposedValue)
                UpdateWallpaperRect();
        }

        private void UpdateWallpaperRect()
        {
            if (displayManager.IsMultiScreen() && userSettings.Settings.WallpaperArrangement == WallpaperArrangement.span)
            {
                if (wallpapers.Count != 0)
                {
                    //wallpapers[0].Play();
                    var screenArea = displayManager.VirtualScreenBounds;
                    Logger.Info($"Updating wallpaper rect(Span): ({screenArea.Width}, {screenArea.Height}).");
                    //For play/pause, setting the new metadata.
                    wallpapers[0].Screen = displayManager.PrimaryDisplayMonitor;
                    if (!NativeMethods.SetWindowPos(wallpapers[0].Handle,
                        1,
                        0,
                        0,
                        screenArea.Width,
                        screenArea.Height,
                        (int)(NativeMethods.SetWindowPosFlags.SWP_NOACTIVATE | NativeMethods.SetWindowPosFlags.SWP_NOZORDER)))
                    {
                        Logger.Info(LogUtil.GetWin32Error("Failed to update wallpaper rect."));
                    }
                }
            }
            else
            {
                int i;
                foreach (var screen in displayManager.DisplayMonitors.ToList())
                {
                    if ((i = wallpapers.FindIndex(x => x.Screen.Equals(screen))) != -1)
                    {
                        //wallpapers[i].Play();
                        Logger.Info($"Updating wallpaper rect(Screen): {wallpapers[i].Screen.Bounds} -> {screen.Bounds}.");
                        //For play/pause, setting the new metadata.
                        wallpapers[i].Screen = screen;

                        var screenArea = displayManager.VirtualScreenBounds;
                        if (!NativeMethods.SetWindowPos(wallpapers[i].Handle,
                            1,
                            (screen.Bounds.X - screenArea.Location.X),
                            (screen.Bounds.Y - screenArea.Location.Y),
                            (screen.Bounds.Width),
                            (screen.Bounds.Height),
                            (int)(NativeMethods.SetWindowPosFlags.SWP_NOACTIVATE | NativeMethods.SetWindowPosFlags.SWP_NOZORDER)))
                        {
                            Logger.Info(LogUtil.GetWin32Error("Failed to update wallpaper rect."));
                        }
                    }
                }
            }
            RefreshDesktop();
        }

        private async Task RestoreDisconnectedWallpapersCoreAsync()
        {
            switch (userSettings.Settings.WallpaperArrangement)
            {
                case WallpaperArrangement.per:
                    await RestorePendingWallpapersCoreAsync();
                    break;
                case WallpaperArrangement.span:
                    // UpdateWallpaperRect handles this arrangement.
                    break;
                case WallpaperArrangement.duplicate:
                    if (wallpapers.Count != 0)
                    {
                        var newScreen = displayManager.DisplayMonitors.FirstOrDefault(screen =>
                            !wallpapers.Any(wp => wp.Screen.Equals(screen)));
                        if (newScreen != null)
                        {
                            // One lock-held load rebuilds the duplicate arrangement.
                            await SetWallpaperCoreAsync(wallpapers[0].Model, newScreen, fireEvent: false);
                        }
                    }
                    break;
            }
        }

        private void RememberDisconnectedWallpaper(WallpaperLayoutModel layout)
        {
            DesktopMutationSequence.RememberPending(wallpapersDisconnected, layout,
                (existing, incoming) => existing.Display != null && incoming.Display != null &&
                    existing.Display.Equals(incoming.Display));
        }

        private Task RestorePendingWallpapersCoreAsync()
        {
            return DesktopMutationSequence.RestorePendingAsync(wallpapersDisconnected, async layout =>
            {
                if (disposedValue)
                    return false;
                var screen = displayManager.DisplayMonitors.FirstOrDefault(x =>
                    layout.Display != null && x.Equals(layout.Display));
                if (screen == null)
                    return false;

                try
                {
                    var libraryItem = wallpaperLibraryFactory.CreateFromDirectory(
                        WallpaperMetadataPolicy.RequireManagedEntry(layout.LivelyInfoPath));
                    Logger.Info($"Restoring wallpaper {libraryItem.Title} | {libraryItem.LivelyInfoFolderPath}");
                    return await SetWallpaperCoreAsync(libraryItem, screen, fireEvent: false);
                }
                catch (Exception error)
                {
                    // Keep the restore intent for retry, including metadata failures.
                    Logger.Error(error, $"Failed to restore wallpaper {layout.LivelyInfoPath}.");
                    return false;
                }
            });
        }

        /// <summary>
        /// Restore wallpaper from save. Startup remains an observed asynchronous
        /// boundary; no synchronous dispatcher wait or queued recursive load.
        /// </summary>
        public void RestoreWallpaper() => _ = RestoreSavedWallpaperAsync();

        private async Task RestoreSavedWallpaperAsync()
        {
            try
            {
                await DesktopMutationSequence.RunAsync(semaphoreSlimWallpaperLoadingLock, async () =>
                {
                    if (disposedValue)
                        return;

                    // Layout publication clears the settings list. Never enumerate
                    // that live list across an awaited load or notification.
                    var saved = userSettings.WallpaperLayout.ToArray();
                    var arrangement = userSettings.Settings.WallpaperArrangement;
                    if (arrangement == WallpaperArrangement.span || arrangement == WallpaperArrangement.duplicate)
                    {
                        if (saved.Length != 0 && displayManager.PrimaryDisplayMonitor != null)
                        {
                            var libraryItem = wallpaperLibraryFactory.CreateFromDirectory(
                                WallpaperMetadataPolicy.RequireManagedEntry(saved[0].LivelyInfoPath));
                            if (await SetWallpaperCoreAsync(libraryItem, displayManager.PrimaryDisplayMonitor, fireEvent: false)
                                && !disposedValue)
                                WallpaperChanged?.Invoke(this, EventArgs.Empty);
                        }
                    }
                    else if (arrangement == WallpaperArrangement.per)
                    {
                        foreach (var layout in saved)
                        {
                            if (layout?.Display == null)
                            {
                                Logger.Warn("Skipping saved wallpaper without a display identity.");
                                continue;
                            }
                            RememberDisconnectedWallpaper(layout);
                        }

                        await RestorePendingWallpapersCoreAsync();
                        if (!disposedValue)
                            WallpaperChanged?.Invoke(this, EventArgs.Empty);
                    }
                });
            }
            catch (Exception error)
            {
                Logger.Error(error, "Failed to restore saved wallpapers.");
            }
        }

        public Task CloseAllWallpapersAsync() =>
            DesktopMutationSequence.RunAsync(semaphoreSlimWallpaperLoadingLock, () =>
                disposedValue ? Task.CompletedTask : CloseAllWallpapersCoreAsync(true));

        public Task CloseWallpaperAsync(DisplayMonitor display) =>
            CloseMatchingWallpapersAsync(x => x.Screen.Equals(display));

        public Task CloseWallpaperAsync(WallpaperType type) =>
            CloseMatchingWallpapersAsync(x => x.Category == type);

        public Task CloseWallpaperAsync(LibraryModel wp) =>
            CloseMatchingWallpapersAsync(x => x.Model.LivelyInfoFolderPath == wp.LivelyInfoFolderPath);

        private Task CloseMatchingWallpapersAsync(Predicate<IWallpaper> matches) =>
            DesktopMutationSequence.RunAsync(semaphoreSlimWallpaperLoadingLock, () =>
                disposedValue ? Task.CompletedTask : CloseWallpapersCoreAsync(matches, true));

        // The caller holds the mutation gate throughout the awaited operation.
        private async Task CloseAllWallpapersCoreAsync(bool fireEvent)
        {
            // Retry staged resources even when active removal partially fails.
            var errors = new List<Exception>();
            try { await CloseWallpapersCoreAsync(_ => true, fireEvent); }
            catch (Exception error) { errors.Add(error); }
            if (!disposedValue)
            {
                try { await WallpaperAttachmentTransaction.RetryCleanupAsync(pendingWallpaperCleanup, DisposeStagedWallpaperAsync); }
                catch (Exception error) { errors.Add(error); }
            }
            WallpaperRemoval.ThrowFailures(errors);
        }

        private async Task CloseWallpapersCoreAsync(Predicate<IWallpaper> matches, bool fireEvent)
        {
            var targets = wallpapers.FindAll(matches);
            int before = wallpapers.Count;
            try
            {
                await WallpaperRemoval.RemoveActiveAsync(wallpapers, targets,
                    RetireWallpaperActivation, async item =>
                    {
                        await WallpaperRemoval.RunAsync(item is IProcessBackedWallpaper, () =>
                        {
                            item.Close();
                            item.Dispose();
                        });
                        item.Exited -= Wallpaper_Exited;
                    });
            }
            finally
            {
                if (before != wallpapers.Count)
                {
                    PublishWallpaperMembership();
                    if (!disposedValue)
                    {
                        // Explicit removal owns its refresh. Any queued exit
                        // callback for a removed instance becomes obsolete.
                        RefreshDesktop();
                        if (fireEvent)
                            WallpaperChanged?.Invoke(this, EventArgs.Empty);
                    }
                }
            }
        }

        // IDisposable runs during application shutdown. Do not wait for a gate
        // held by an async continuation that may require this dispatcher.
        // If busy, the independent watchdog still owns registered processes.
        private bool CloseWallpapersForShutdown()
        {
            if (!semaphoreSlimWallpaperLoadingLock.Wait(0))
            {
                Logger.Warn("Desktop mutation in progress during shutdown; watchdog retains registered process cleanup.");
                return false;
            }
            try
            {
                foreach (var item in wallpapers.ToArray())
                {
                    try
                    {
                        RetireWallpaperActivation(item);
                        item.Close();
                        item.Dispose();
                        item.Exited -= Wallpaper_Exited;
                        wallpapers.Remove(item);
                    }
                    catch (Exception error)
                    {
                        Logger.Error(error, "Wallpaper shutdown cleanup failed.");
                    }
                }
                PublishWallpaperMembership();
                try { WallpaperAttachmentTransaction.RetryCleanup(pendingWallpaperCleanup, DisposeStagedWallpaper); }
                catch (Exception error) { Logger.Error(error, "Pending wallpaper shutdown cleanup failed."); }
                RefreshDesktop();
                return wallpapers.Count == 0 && pendingWallpaperCleanup.Count == 0;
            }
            finally
            {
                semaphoreSlimWallpaperLoadingLock.Release();
            }
        }

        public void SendMessageWallpaper(string info_path, IpcMessage msg)
        {
            if (disposedValue)
                return;

            foreach (var item in Wallpapers)
            {
                if (item.Model.LivelyInfoFolderPath == info_path)
                    item.SendMessage(msg);
            }
        }

        public void SendMessageWallpaper(DisplayMonitor display, string info_path, IpcMessage msg)
        {
            if (disposedValue)
                return;

            foreach (var item in Wallpapers)
            {
                if (display != null && item.Screen.Equals(display) && info_path == item.Model.LivelyInfoFolderPath)
                    item.SendMessage(msg);
            }
        }

        /// <summary>
        /// Force redraw desktop - clears wallpaper persisting on screen.
        /// </summary>
        public void RefreshDesktop()
        {
            // Otherwise will destroy the current WorkerW
            if (isRaisedDesktopWithLayeredShellView)
                return;

            NativeMethods.SystemParametersInfo(NativeMethods.SPI_SETDESKWALLPAPER, 0, null, NativeMethods.SPIF_UPDATEINIFILE);
        }

        private bool TryAttachToDesktop(IntPtr hwnd)
        {
            if (IsWindows7)
            {
                if (!TrySetDesktopParent(hwnd, progman))
                    return false;
            }
            else
            {
                if (isRaisedDesktopWithLayeredShellView && !isWorkerWParent)
                {
                    WindowUtil.SetWindowStyle(hwnd, NativeMethods.WindowStyles.WS_CHILD);
                    // Adds WS_EX_LAYERED if required.
                    // Note: Godot fails to apply WS_EX_LAYERED if attached after SetParent.
                    WindowUtil.SetWindowTransparency(hwnd, 255);

                    if (!TrySetDesktopParent(hwnd, progman))
                        return false;

                    var windowFlags = (int)(NativeMethods.SetWindowPosFlags.SWP_NOMOVE
                        | NativeMethods.SetWindowPosFlags.SWP_NOSIZE
                        | NativeMethods.SetWindowPosFlags.SWP_NOACTIVATE);

                    if (!NativeMethods.SetWindowPos(hwnd,
                        (int)shellDLL_DefView,
                        0,
                        0,
                        0,
                        0,
                        windowFlags))
                        return false;
                    EnsureWorkerWZOrder();
                }
                else
                {
                    if (!TrySetDesktopParent(hwnd, workerW))
                        return false;
                }
            }
            return HasDesktopParent(hwnd, ExpectedDesktopParent);
        }

        private void EnsureWorkerWZOrder()
        {
            if (!isRaisedDesktopWithLayeredShellView || isWorkerWParent)
                return;

            if (WindowUtil.GetLastChildWindow(progman) != workerW)
            {
                Logger.Error("Unexpected WorkerW Z-order.");
                var windowFlags = (int)(NativeMethods.SetWindowPosFlags.SWP_NOMOVE
                    | NativeMethods.SetWindowPosFlags.SWP_NOSIZE
                    | NativeMethods.SetWindowPosFlags.SWP_NOACTIVATE);

                NativeMethods.SetWindowPos(workerW,
                    (int)NativeMethods.HWNDInsertAfter.HWND_BOTTOM,
                    0,
                    0,
                    0,
                    0,
                    windowFlags);
            }
        }

        private void WndProc_TaskbarCreated(object sender, EventArgs e)
        {
            if (disposedValue)
                return;
            desktopEvents.TryRun("Explorer recovery failed.", token =>
                DesktopMutationSequence.RunIfAsync(semaphoreSlimWallpaperLoadingLock,
                    () => !disposedValue, async () =>
                    {
                        Logger.Info("WM_TASKBARCREATED: New taskbar created.");
                        // Read the current Explorer identity inside the gate: several
                        // notifications may have arrived while a reset was running.
                        int newExplorerPid = GetTaskbarExplorerPid();
                        if (!explorerHistory.IsNewExplorer(newExplorerPid))
                            return;

                        Logger.Info($"Explorer crashed, pid mismatch: {explorerHistory.PreviousPid} != {newExplorerPid}");
                        if (explorerHistory.IsRepeatedCrash(userSettings.Settings.TaskbarCrashTimeOutDelay))
                        {
                            Logger.Warn("Explorer restarted multiple times within the configured recovery interval.");
                            QueueExplorerWarning();
                            // Preserve repeated-crash close-first policy without
                            // letting a competing load interleave close and reset.
                            await CloseAllWallpapersCoreAsync(true);
                        }

                        await ResetWallpaperCoreAsync();
                        if (!disposedValue)
                            explorerHistory.RecordRecovery(newExplorerPid);
                    }, token));
        }

        private void QueueExplorerWarning()
        {
            if (disposedValue)
                return;

            // A tray notification does not wait for user acknowledgement or
            // enter a modal loop. The actual dispatch is owned by desktopEvents.
            explorerWarning.TryQueue(async token =>
            {
                await Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    if (disposedValue || token.IsCancellationRequested)
                        return;
                    // Use the existing Core tray service only on its dispatcher,
                    // not from a detached worker or constructor dependency cycle.
                    if (App.Services.GetService(typeof(ISystray)) is ISystray tray)
                        tray.ShowBalloonNotification(4000,
                            $"{Properties.Resources.TitleAppName} - {Properties.Resources.TextError}",
                            Properties.Resources.DescExplorerCrash);
                }, DispatcherPriority.Normal, token).Task;
            });
        }

        private void SystemEvents_SessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            if (disposedValue || e.Reason != SessionSwitchReason.SessionUnlock)
                return;

            unlockRecovery.TrySchedule(token => SessionUnlockRecovery.RecoverAsync(
                semaphoreSlimWallpaperLoadingLock,
                () => !userSettings.Settings.IsRestartAfterLockscreen &&
                    DesktopWorkerW != IntPtr.Zero && NativeMethods.IsWindow(DesktopWorkerW),
                () => !disposedValue &&
                    (userSettings.Settings.IsRestartAfterLockscreen ||
                     workerW == IntPtr.Zero || !NativeMethods.IsWindow(workerW) ||
                     wallpapers.Any(x => x.IsExited)),
                async () =>
                {
                    Logger.Info("Desktop unlocked, recovering wallpaper service.");
                    await ResetWallpaperCoreAsync();
                }, token));
        }

        private void RawInput_MouseMoveRaw(object sender, MouseRawArgs e)
        {
            if (disposedValue)
                return;

            // Don't forward when not on desktop unless configured.
            if (userSettings.Settings.InputForward == InputForwardMode.off || !IsDesktop() && !userSettings.Settings.MouseInputMovAlways)
                return;

            try
            {
                ForwardMouseToWallpapers(e.X, e.Y, InputUtil.MouseMove);
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
            }
        }

        private void RawInput_MouseDownRaw(object sender, MouseClickRawArgs e)
        {
            if (disposedValue)
                return;

            if (userSettings.Settings.InputForward == InputForwardMode.off || !IsDesktop())
                return;

            try
            {
                switch (e.Button)
                {
                    case RawInputMouseBtn.left:
                        if (!InputUtil.IsMouseButtonsSwapped)
                            ForwardMouseToWallpapers(e.X, e.Y, InputUtil.MouseLeftButtonDown);
                        break;
                    case RawInputMouseBtn.right:
                        if (InputUtil.IsMouseButtonsSwapped)
                            ForwardMouseToWallpapers(e.X, e.Y, InputUtil.MouseLeftButtonDown);
                        break;
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
            }
        }

        private void RawInput_MouseUpRaw(object sender, MouseClickRawArgs e)
        {
            if (disposedValue)
                return;

            if (userSettings.Settings.InputForward == InputForwardMode.off || !IsDesktop())
                return;

            try
            {
                switch (e.Button)
                {
                    case RawInputMouseBtn.left:
                        if (!InputUtil.IsMouseButtonsSwapped)
                            ForwardMouseToWallpapers(e.X, e.Y, InputUtil.MouseLeftButtonUp);
                        break;
                    case RawInputMouseBtn.right:
                        if (InputUtil.IsMouseButtonsSwapped)
                            ForwardMouseToWallpapers(e.X, e.Y, InputUtil.MouseLeftButtonUp);
                        break;
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
            }
        }

        private void RawInput_KeyboardClickRaw(object sender, KeyboardClickRawArgs e)
        {
            if (disposedValue)
                return;

            try
            {
                // Don't forward when not on desktop.
                if (userSettings.Settings.InputForward != InputForwardMode.mousekeyboard || !IsDesktop())
                    return;

                // Detect active wallpaper based on cursor.
                if (!NativeMethods.GetCursorPos(out NativeMethods.POINT P))
                    return;

                var display = displayManager.GetDisplayMonitorFromPoint(new System.Drawing.Point(P.X, P.Y));
                foreach (var wallpaper in Wallpapers)
                {
                    if (wallpaper.Category.IsDeviceInputAllowed() &&
                        (display.Equals(wallpaper.Screen) || userSettings.Settings.WallpaperArrangement == WallpaperArrangement.span))
                    {
                        InputUtil.ForwardMessageKeyboard(wallpaper.InputHandle, e.WindowMessage, e.VirtualKey, e.ScanCode, e.IsKeyDown);
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
            }
        }

        private void ForwardMouseToWallpapers(int x, int y, Action<IntPtr, int, int> forwardAction)
        {
            var display = displayManager.GetDisplayMonitorFromPoint(new System.Drawing.Point(x, y));
            var pos = userSettings.Settings.WallpaperArrangement switch
            {
                WallpaperArrangement.per => InputUtil.ToMouseDisplayLocal(x, y, display.Bounds),
                WallpaperArrangement.span => InputUtil.ToMouseSpanLocal(x, y, displayManager.VirtualScreenBounds),
                WallpaperArrangement.duplicate => InputUtil.ToMouseDisplayLocal(x, y, display.Bounds),
                _ => InputUtil.ToMouseDisplayLocal(x, y, display.Bounds),
            };

            foreach (var wallpaper in Wallpapers)
            {
                if (wallpaper.Category.IsDeviceInputAllowed() &&
                    (wallpaper.Screen.Equals(display) || userSettings.Settings.WallpaperArrangement == WallpaperArrangement.span))
                {
                    forwardAction(wallpaper.InputHandle, pos.X, pos.Y);
                }
            }
        }

        private void Playback_WallpaperControlChanged(object sender, WallpaperControlEventArgs e)
        {
            if (disposedValue)
                return;

            try
            {
                foreach (var wallpaper in Wallpapers)
                {
                    // Skip if targeting specific display and this isn't it
                    if (e.Display != null && !wallpaper.Screen.Equals(e.Display))
                        continue;

                    switch (e.Action)
                    {
                        case WallpaperControlAction.Pause:
                            wallpaper.Pause();
                            break;
                        case WallpaperControlAction.Play:
                            wallpaper.Play();
                            break;
                        case WallpaperControlAction.SetVolume:
                            wallpaper.SetVolume(e.Volume ?? 0);
                            break;
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
            }
        }

        public void StartScreensaverIdleTimer(uint idleTime)
        {
            if (disposedValue || App.IsExclusiveScreensaverMode)
                return;

            if (idleTime == 0)
                StopScreensaverIdleTimer();
            else if (screensaverIdleLoop.Start(idleTime))
                Logger.Info("Starting screensaver idle wait {0}ms..", idleTime);
        }

        public void StopScreensaverIdleTimer()
        {
            if (screensaverIdleLoop.Stop())
                Logger.Info("Stopping screensaver idle wait..");
        }

        private async Task CheckScreensaverIdleAsync(uint idleTime, Func<bool> isCurrent)
        {
            if (disposedValue || !isCurrent())
                return;

            // Only start if input idle, non exclusive window and smtc media playback.
            if (SystemIdleUtil.GetLastInputTime() >= idleTime
                && !SystemIdleUtil.IsExclusiveFullScreenAppRunning()
                && !await SystemIdleUtil.IsSmtcPlayingAsync().ConfigureAwait(false)
                && !disposedValue && isCurrent())
            {
                // Use one membership snapshot for this entire audio-session decision.
                var currentWallpapers = Wallpapers;
                if (!userSettings.Settings.ScreensaverAudioIdleCheck ||
                    SystemIdleUtil.GetActiveAudioSessionPids().All(p => currentWallpapers.Any(w => w.Pid != null && w.Pid == p)))
                {
                    // A stop/reconfiguration invalidates the old sample. A start
                    // already admitted by the screensaver retains its own lifetime.
                    if (!disposedValue && isCurrent())
                        await screensaver.StartAsync(userSettings.Settings.ScreensaverFadeIn).ConfigureAwait(false);
                }
            }
        }

        private bool IsDesktop()
        {
            IntPtr hWnd = NativeMethods.GetForegroundWindow();
            return (IntPtr.Equals(hWnd, original_WorkerW) || IntPtr.Equals(hWnd, progman));
        }

        private static int GetTaskbarExplorerPid()
        {
            _ = NativeMethods.GetWindowThreadProcessId(NativeMethods.FindWindow("Shell_TrayWnd", null), out int pid);
            return pid;
        }

        private static bool IsWindows7 => 
            Environment.OSVersion.Version.Major == 6 && Environment.OSVersion.Version.Minor == 1;

        // Called from the dispatcher before service-provider disposal. Stop
        // admission immediately, then await the existing mutation and drain
        // active plus staged ownership without publishing an empty saved layout.
        public Task<bool> ShutdownAsync(CancellationToken cancellationToken) =>
            mutationLifetime.DrainAsync(semaphoreSlimWallpaperLoadingLock, StopDesktopSources,
                async () =>
                {
                    var errors = new List<Exception>();
                    // The source was sealed before taking the mutation gate.
                    // Join the actual idle check before dependency disposal.
                    try { await screensaverIdleLoop.SealAsync(); }
                    catch (Exception error) { errors.Add(error); }
                    try { await CloseWallpapersCoreAsync(_ => true, false); }
                    catch (Exception error) { errors.Add(error); }
                    try { await WallpaperAttachmentTransaction.RetryCleanupAsync(pendingWallpaperCleanup, DisposeStagedWallpaperAsync); }
                    catch (Exception error) { errors.Add(error); }
                    try { RefreshDesktop(); }
                    catch (Exception error) { errors.Add(error); }
                    WallpaperRemoval.ThrowFailures(errors);
                    return wallpapers.Count == 0 && pendingWallpaperCleanup.Count == 0;
                }, cancellationToken,
                () => Task.WhenAll(unlockRecovery.SealAsync(), desktopEvents.SealAsync()),
                // Capture may depend on player exit. Join only after cleanup
                // attempts and after releasing the desktop mutation gate.
                activationEffects.SealAsync);

        private void StopDesktopSources()
        {
            _ = unlockRecovery.SealAsync();
            _ = desktopEvents.SealAsync();
            _ = activationEffects.SealAsync();
            WallpaperChanged -= SetupDesktop_WallpaperChanged;
            SystemEvents.SessionSwitch -= SystemEvents_SessionSwitch;
            displayManager.DisplayUpdated -= DisplaySettingsChanged_Hwnd;
            WndProc.TaskbarCreated -= WndProc_TaskbarCreated;
            playback.WallpaperControlChanged -= Playback_WallpaperControlChanged;
            rawInput.MouseMoveRaw -= RawInput_MouseMoveRaw;
            rawInput.MouseDownRaw -= RawInput_MouseDownRaw;
            rawInput.MouseUpRaw -= RawInput_MouseUpRaw;
            rawInput.KeyboardClickRaw -= RawInput_KeyboardClickRaw;
            _ = screensaverIdleLoop.SealAsync();

            // Even a busy mutation must no longer apply its activation
            // effects. Concurrent new registrations also see IsStopping
            // at the next attachment/application validity check.
            foreach (var entry in activationGates)
                entry.Value.Retire();

            if (workerWHook != null)
            {
                workerWHook.EventReceived -= WorkerWHook_EventReceived;
                workerWHook.Dispose();
            }
        }

        protected virtual void Dispose(bool disposing)
        {
            // The normal application path has already awaited ShutdownAsync.
            // Preserve a non-waiting synchronous fallback for direct disposal.
            if (!mutationLifetime.TryBeginShutdown())
                return;

            bool drained = false;
            try
            {
                if (disposing)
                {
                    StopDesktopSources();
                    drained = CloseWallpapersForShutdown();
                }
            }
            catch (Exception error)
            {
                Logger.Error(error, "Synchronous desktop shutdown failed.");
            }
            finally
            {
                mutationLifetime.CompleteShutdown(drained);
            }
        }

        // // TODO: override finalizer only if 'Dispose(bool disposing)' has code to free unmanaged resources
        // ~WinDesktopCore()
        // {
        //     // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
        //     Dispose(disposing: false);
        // }

        public void Dispose()
        {
            // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
            Dispose(disposing: true);
            GC.SuppressFinalize(this);
        }
    }
}
