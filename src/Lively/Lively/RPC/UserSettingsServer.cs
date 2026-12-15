using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Lively.Common.Services;
using Lively.Services;
using Lively.Common.Helpers.Archive;
using System;
using Lively.Core;
using Lively.Core.Display;
using Lively.Extensions;
using Lively.Grpc.Common.Proto.Settings;
using Lively.Helpers;
using Lively.Models;
using Lively.Models.Enums;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace Lively.RPC
{
    internal class UserSettingsServer : SettingsService.SettingsServiceBase
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
        private readonly IDisplayManager displayManager;
        private readonly IDesktopCore desktopCore;
        private readonly ITransparentTbService ttbService;
        private readonly IUserSettingsService userSettings;
        private readonly IRunnerService runner;
        private readonly IResourceService i18n;
        private readonly ISystray sysTray;

        private readonly object settingsWriteLock = new object();

        public UserSettingsServer(IDisplayManager displayManager,
            IUserSettingsService userSettings,
            IDesktopCore desktopCore,
            IRunnerService runner,
            ISystray sysTray,
            IResourceService i18n,
            ITransparentTbService ttbService)
        {
            this.displayManager = displayManager;
            this.userSettings = userSettings;
            this.desktopCore = desktopCore;
            this.ttbService = ttbService;
            this.sysTray = sysTray;
            this.runner = runner;
            this.i18n = i18n;
        }

        public override Task<AppRulesSettings> GetAppRulesSettings(Empty _, ServerCallContext context)
        {
            var resp = new AppRulesSettings();
            foreach (var app in userSettings.AppRules)
            {
                resp.AppRules.Add(new AppRulesDataModel
                {
                    AppName = app.AppName,
                    Rule = (Grpc.Common.Proto.Settings.AppRules)((int)app.Rule)
                });
            }
            return Task.FromResult(resp);
        }

        public override Task<Empty> SetAppRulesSettings(AppRulesSettings req, ServerCallContext context)
        {
            var candidate = req.AppRules.Select(item =>
                new ApplicationRulesModel(item.AppName, (Models.Enums.AppRules)(int)item.Rule)).ToList();
            userSettings.ReplaceAppRules(candidate);
            return Task.FromResult(new Empty());
        }

        public override async Task<Empty> SetSettings(SettingsDataModel req, ServerCallContext context)
        {
            string libraryRoot;
            try { libraryRoot = StartupStoragePolicy.RequireDefaultLibrary(req.WallpaperDir); }
            catch (Exception)
            {
                throw new RpcException(new Status(StatusCode.InvalidArgument, "Only the default fork library is supported."));
            }
            bool restartRequired;
            // Serialize RPC commits and their immediate side effects, but
            // never hold this lock through the asynchronous frontend restart.
            lock (settingsWriteLock)
            {
                var (before, after) = userSettings.UpdateSettings(settings =>
                {
                    settings.Startup = req.Startup;
                    settings.Language = req.Language;
                    settings.SysTrayIcon = req.SysTrayIcon;
                    settings.SystemTaskbarTheme = (Models.Enums.TaskbarTheme)req.SystemTaskbarTheme;
                    settings.ScreensaverIdleDelay = (Models.Enums.ScreensaverIdleTime)((int)req.ScreensaverIdleWait);
                    settings.SavedURL = req.SavedUrl;
                    settings.ProcessMonitorAlgorithm = (ProcessMonitorAlgorithm)((int)req.ProcessMonitorAlogorithm);
                    settings.SelectedDisplay = displayManager.DisplayMonitors.FirstOrDefault(x => req.SelectedDisplay.DeviceId == x.DeviceId) ?? displayManager.PrimaryDisplayMonitor;
                    settings.WallpaperArrangement = (WallpaperArrangement)((int)req.WallpaperArrangement);
                    settings.AppVersion = req.AppVersion;
                    settings.AppPreviousVersion = req.AppPreviousVersion;
                    settings.ScreensaverType = (ScreensaverType)req.ScreensaverType;
                    settings.ScreensaverArragement = (WallpaperArrangement)req.ScreensaverArrangement;
                    settings.IsFirstRun = req.IsFirstRun;
                    settings.ControlPanelOpened = req.ControlPanelOpened;
                    settings.AppFocusPause = (Models.Enums.AppRules)((int)req.AppFocusPause);
                    settings.AppFullscreenPause = (Models.Enums.AppRules)((int)req.AppFullscreenPause);
                    settings.BatteryPause = (Models.Enums.AppRules)((int)req.BatteryPause);
                    settings.VideoPlayer = (LivelyMediaPlayer)((int)req.VideoPlayer);
                    settings.VideoPlayerHwAccel = req.VideoPlayerHwAccel;
                    settings.WebBrowser = (LivelyWebBrowser)((int)req.WebBrowser);
                    settings.GifPlayer = (LivelyGifPlayer)((int)req.GifPlayer);
                    settings.PicturePlayer = (LivelyPicturePlayer)((int)req.PicturePlayer);
                    settings.WallpaperWaitTime = req.WallpaperWaitTime;
                    settings.ProcessTimerInterval = req.ProcessTimerInterval;
                    settings.StreamQuality = (Models.Enums.StreamQualitySuggestion)((int)req.StreamQuality);
                    settings.LivelyZipGenerate = req.LivelyZipGenerate;
                    settings.ScalerVideo = (WallpaperScaler)((int)req.ScalerVideo);
                    settings.ScalerGif = (WallpaperScaler)((int)req.ScalerGif);
                    settings.GifCapture = req.GifCapture;
                    settings.MultiFileAutoImport = req.MultiFileAutoImport;
                    settings.SafeShutdown = req.SafeShutdown;
                    settings.IsRestart = req.IsRestart;
                    settings.InputForward = (Models.Enums.InputForwardMode)req.InputForward;
                    settings.MouseInputMovAlways = req.MouseInputMovAlways;
                    settings.TileSize = req.TileSize;
                    settings.UIMode = (LivelyGUIState)((int)req.LivelyGuiRendering);
                    settings.WallpaperDir = libraryRoot;
                    settings.WallpaperDirMoveExistingWallpaperNewDir = false;
                    settings.WebDebugPort = req.WebDebugPort;
                    settings.AutoDetectOnlineStreams = req.AutoDetectOnlineStreams;
                    settings.ExtractStreamMetaData = req.ExtractStreamMetaData;
                    settings.WallpaperBundleVersion = req.WallpaperBundleVersion;
                    settings.AudioVolumeGlobal = req.AudioVolumeGlobal;
                    settings.AudioOnlyOnDesktop = req.AudioOnlyOnDesktop;
                    settings.WallpaperScaling = (WallpaperScaler)req.WallpaperScaling;
                    settings.CefDiskCache = req.CefDiskCache;
                    settings.DebugMenu = req.DebugMenu;
                    settings.IsBetaOptIn = req.TestBuild;
                    settings.ApplicationTheme = (Models.Enums.AppTheme)req.ApplicationTheme;
                    settings.RemoteDesktopPause = (Models.Enums.AppRules)req.RemoteDesktopPause;
                    settings.PowerSaveModePause = (Models.Enums.AppRules)req.PowerSaveModePause;
                    settings.LockScreenAutoWallpaper = req.LockScreenAutoWallpaper;
                    settings.DesktopAutoWallpaper = req.DesktopAutoWallpaper;
                    settings.ScreensaverOledWarning = req.ScreensaverOledWarning;
                    settings.ScreensaverEmptyScreenShowBlack = req.ScreensaverEmptyScreenShowBlack;
                    settings.ScreensaverLockOnResume = req.ScreensaverLockOnResume;
                    settings.KeepAwakeUI = req.KeepAwakeUi;
                    settings.DisplayPauseSettings = (DisplayPause)req.DisplayPauseSettings;
                    settings.RememberSelectedScreen = req.RememberSelectedScreen;
                    settings.IsUpdated = req.Updated;
                    settings.IsUpdatedNotify = req.UpdatedNotify;
                    settings.ApplicationThemeBackground = (Models.Enums.AppThemeBackground)req.ApplicationThemeBackground;
                    settings.ApplicationThemeBackgroundPath = req.ApplicationThemeBackgroundPath;
                    settings.ThemeBundleVersion = req.ThemeBundleVersion;
                    settings.IsScreensaverPluginNotify = req.ScreensaverPluginNotify;
                    settings.ScreensaverGlobalVolume = req.ScreensaverVolumeGlobal;
                    settings.ScreensaverFadeIn = req.ScreensaverFadeIn;
                    settings.VideoTargetColorSpaceMode = (TargetColorspaceHintMode)req.VideoTargetColorSpaceMode;
                    settings.VisualizerAudioDeviceId = req.VisualizerAudioDeviceId;
                    settings.DisplayAudioOutput = (Models.Enums.DisplayAudioMode)req.DisplayAudioOutput;
                    settings.SelectedAudioOutputDisplay = displayManager.DisplayMonitors.FirstOrDefault(x => req.SelectedAudioOutputDisplay.DeviceId == x.DeviceId) ?? displayManager.PrimaryDisplayMonitor;
                    settings.IsRestartAfterLockscreen = req.RestartAfterLockscreen;
                });

                // Only apply external effects after the document commit.
                restartRequired = before.ApplicationTheme != after.ApplicationTheme;
                if (before.Startup != after.Startup)
                    _ = WindowsStartup.TrySetStartup(after.Startup);

                if (before.Language != after.Language)
                    _ = Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new ThreadStart(delegate
                    {
                        i18n.SetCulture(userSettings.Settings.Language);
                    }));

                if (before.SysTrayIcon != after.SysTrayIcon)
                    _ = Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new ThreadStart(delegate
                    {
                        sysTray.Visibility(userSettings.Settings.SysTrayIcon);
                    }));

                if (before.SystemTaskbarTheme != after.SystemTaskbarTheme)
                    ttbService.Start(after.SystemTaskbarTheme);

                if (restartRequired)
                    _ = Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new ThreadStart(delegate
                    {
                        App.ChangeTheme(userSettings.Settings.ApplicationTheme);
                    }));

                if (before.ScreensaverIdleDelay != after.ScreensaverIdleDelay)
                {
                    if (after.ScreensaverIdleDelay == Models.Enums.ScreensaverIdleTime.none)
                        desktopCore.StopScreensaverIdleTimer();
                    else
                        desktopCore.StartScreensaverIdleTimer(after.ScreensaverIdleDelay.ToMilliseconds());
                }
            }
            if (restartRequired)
                await RunnerService.RestartAsync(runner);
            return new Empty();
        }

        public override Task<SettingsDataModel> GetSettings(Empty _, ServerCallContext context)
        {
            var settings = userSettings.Settings;
            var resp = new SettingsDataModel()
            {
                SavedUrl = settings.SavedURL,
                ProcessMonitorAlogorithm = (ProcessMonitorRule)((int)settings.ProcessMonitorAlgorithm),
                WallpaperArrangement = (WallpaperArrangementRule)settings.WallpaperArrangement,
                SelectedDisplay = new GetScreensResponse()
                {
                    DeviceId = settings.SelectedDisplay.DeviceId ?? string.Empty,
                    DeviceName = settings.SelectedDisplay.DeviceName ?? string.Empty,
                    DisplayName = settings.SelectedDisplay.DisplayName ?? string.Empty,
                    HMonitor = settings.SelectedDisplay.HMonitor.ToInt32(),
                    IsPrimary = settings.SelectedDisplay.IsPrimary,
                    Index = settings.SelectedDisplay.Index,
                    WorkingArea = new Rectangle()
                    {
                        X = settings.SelectedDisplay.WorkingArea.X,
                        Y = settings.SelectedDisplay.WorkingArea.Y,
                        Width = settings.SelectedDisplay.WorkingArea.Width,
                        Height = settings.SelectedDisplay.WorkingArea.Height
                    },
                    Bounds = new Rectangle()
                    {
                        X = settings.SelectedDisplay.Bounds.X,
                        Y = settings.SelectedDisplay.Bounds.Y,
                        Width = settings.SelectedDisplay.Bounds.Width,
                        Height = settings.SelectedDisplay.Bounds.Height
                    }
                },
                AppVersion = settings.AppVersion,
                AppPreviousVersion = settings.AppPreviousVersion,
                ScreensaverArrangement = (WallpaperArrangementRule)settings.ScreensaverArragement,
                ScreensaverType = (ScreensaverTypeRule)settings.ScreensaverType,
                Startup = settings.Startup,
                IsFirstRun = settings.IsFirstRun,
                ControlPanelOpened = settings.ControlPanelOpened,
                AppFocusPause = (Grpc.Common.Proto.Settings.AppRules)((int)settings.AppFocusPause),
                AppFullscreenPause = (Grpc.Common.Proto.Settings.AppRules)((int)settings.AppFullscreenPause),
                BatteryPause = (Grpc.Common.Proto.Settings.AppRules)((int)settings.BatteryPause),
                VideoPlayer = (MediaPlayer)((int)settings.VideoPlayer),
                VideoPlayerHwAccel = settings.VideoPlayerHwAccel,
                WebBrowser = (WebBrowser)((int)settings.WebBrowser),
                GifPlayer = (GifPlayer)((int)settings.GifPlayer),
                PicturePlayer = (PicturePlayer)(((int)settings.PicturePlayer)),
                WallpaperWaitTime = settings.WallpaperWaitTime,
                ProcessTimerInterval = settings.ProcessTimerInterval,
                StreamQuality = (Grpc.Common.Proto.Settings.StreamQualitySuggestion)((int)settings.StreamQuality),
                LivelyZipGenerate = settings.LivelyZipGenerate,
                ScalerVideo = (WallpaperScalerRule)((int)settings.ScalerVideo),
                ScalerGif = (WallpaperScalerRule)((int)settings.ScalerGif),
                GifCapture = settings.GifCapture,
                MultiFileAutoImport = settings.MultiFileAutoImport,
                SafeShutdown = settings.SafeShutdown,
                IsRestart = settings.IsRestart,
                InputForward = (Grpc.Common.Proto.Settings.InputForwardMode)((int)settings.InputForward),
                MouseInputMovAlways = settings.MouseInputMovAlways,
                TileSize = settings.TileSize,
                LivelyGuiRendering = (GuiMode)settings.UIMode,
                WallpaperDir = settings.WallpaperDir,
                WallpaperDirMoveExistingWallpaperNewDir = settings.WallpaperDirMoveExistingWallpaperNewDir,
                SysTrayIcon = settings.SysTrayIcon,
                WebDebugPort = settings.WebDebugPort,
                AutoDetectOnlineStreams = settings.AutoDetectOnlineStreams,
                ExtractStreamMetaData = settings.ExtractStreamMetaData,
                WallpaperBundleVersion = settings.WallpaperBundleVersion,
                AudioVolumeGlobal = settings.AudioVolumeGlobal,
                AudioOnlyOnDesktop = settings.AudioOnlyOnDesktop,
                WallpaperScaling = (WallpaperScalerRule)settings.WallpaperScaling,
                CefDiskCache = settings.CefDiskCache,
                DebugMenu = settings.DebugMenu,
                TestBuild = settings.IsBetaOptIn,
                ApplicationTheme = (Grpc.Common.Proto.Settings.AppTheme)settings.ApplicationTheme,
                RemoteDesktopPause = (Grpc.Common.Proto.Settings.AppRules)settings.RemoteDesktopPause,
                PowerSaveModePause = (Grpc.Common.Proto.Settings.AppRules)settings.PowerSaveModePause,
                LockScreenAutoWallpaper = settings.LockScreenAutoWallpaper,
                DesktopAutoWallpaper = settings.DesktopAutoWallpaper,
                SystemTaskbarTheme = (Grpc.Common.Proto.Settings.TaskbarTheme)((int)settings.SystemTaskbarTheme),
                ScreensaverIdleWait = (Grpc.Common.Proto.Settings.ScreensaverIdleTime)((uint)settings.ScreensaverIdleDelay),
                ScreensaverOledWarning = settings.ScreensaverOledWarning,
                ScreensaverEmptyScreenShowBlack = settings.ScreensaverEmptyScreenShowBlack,
                ScreensaverLockOnResume = settings.ScreensaverLockOnResume,
                Language = settings.Language,
                KeepAwakeUi = settings.KeepAwakeUI,
                DisplayPauseSettings = (DisplayPauseRule)settings.DisplayPauseSettings,
                RememberSelectedScreen = settings.RememberSelectedScreen,
                Updated = settings.IsUpdated,
                UpdatedNotify = settings.IsUpdatedNotify,
                ApplicationThemeBackground = (Grpc.Common.Proto.Settings.AppThemeBackground)settings.ApplicationThemeBackground,
                ApplicationThemeBackgroundPath = settings.ApplicationThemeBackgroundPath ?? string.Empty,
                ThemeBundleVersion = settings.ThemeBundleVersion,
                ScreensaverPluginNotify = settings.IsScreensaverPluginNotify,
                ScreensaverVolumeGlobal = settings.ScreensaverGlobalVolume,
                ScreensaverFadeIn = settings.ScreensaverFadeIn,
                VideoTargetColorSpaceMode = (TargetColorSpaceMode)settings.VideoTargetColorSpaceMode,
                VisualizerAudioDeviceId = settings.VisualizerAudioDeviceId ?? string.Empty,
                DisplayAudioOutput = (Grpc.Common.Proto.Settings.DisplayAudioMode)settings.DisplayAudioOutput,
                SelectedAudioOutputDisplay = new GetScreensResponse()
                {
                    DeviceId = settings.SelectedAudioOutputDisplay.DeviceId ?? string.Empty,
                    DeviceName = settings.SelectedAudioOutputDisplay.DeviceName ?? string.Empty,
                    DisplayName = settings.SelectedAudioOutputDisplay.DisplayName ?? string.Empty,
                    HMonitor = settings.SelectedAudioOutputDisplay.HMonitor.ToInt32(),
                    IsPrimary = settings.SelectedAudioOutputDisplay.IsPrimary,
                    Index = settings.SelectedAudioOutputDisplay.Index,
                    WorkingArea = new Rectangle()
                    {
                        X = settings.SelectedAudioOutputDisplay.WorkingArea.X,
                        Y = settings.SelectedAudioOutputDisplay.WorkingArea.Y,
                        Width = settings.SelectedAudioOutputDisplay.WorkingArea.Width,
                        Height = settings.SelectedAudioOutputDisplay.WorkingArea.Height
                    },
                    Bounds = new Rectangle()
                    {
                        X = settings.SelectedAudioOutputDisplay.Bounds.X,
                        Y = settings.SelectedAudioOutputDisplay.Bounds.Y,
                        Width = settings.SelectedAudioOutputDisplay.Bounds.Width,
                        Height = settings.SelectedAudioOutputDisplay.Bounds.Height
                    }
                },
                RestartAfterLockscreen = settings.IsRestartAfterLockscreen,
            };
            return Task.FromResult(resp);
        }
    }
}
