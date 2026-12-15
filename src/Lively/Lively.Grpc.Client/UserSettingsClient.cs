using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Lively.Common;
using Lively.Grpc.Common.Proto.Settings;
using Lively.Models;
using Lively.Models.Enums;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Grpc.Client
{
    public class UserSettingsClient : IUserSettingsClient
    {
        public SettingsModel Settings { get; private set; }
        public List<ApplicationRulesModel> AppRules => rulesState.GetSnapshot();

        private readonly SettingsService.SettingsServiceClient client;
        private static readonly TimeSpan SettingsBudget = TimeSpan.FromSeconds(30);
        private readonly SettingsRpcSequence settingsSequence = new SettingsRpcSequence(SettingsBudget);
        private readonly ApplicationRulesClientState rulesState = new ApplicationRulesClientState(SettingsBudget);

        private static Task<T> InvokeAsync<T>(Func<CancellationToken, AsyncUnaryCall<T>> start, TimeSpan budget)
        {
            return BoundedCommandWait.RunAsync<T>(async token =>
            {
                using var call = start(token);
                return await call.ResponseAsync.ConfigureAwait(false);
            }, budget);
        }

        public UserSettingsClient()
        {
            client = new SettingsService.SettingsServiceClient(ForkPipeChannel.Create());

            Task.Run(async () =>
            {
                await LoadAsync<SettingsModel>().ConfigureAwait(false);
                await LoadAsync<List<ApplicationRulesModel>>().ConfigureAwait(false);
            }).Wait();
        }

        public void Save<T>() => SaveAsync<T>().GetAwaiter().GetResult();

        public async Task SaveAsync<T>()
        {
            if (typeof(T) == typeof(SettingsModel))
            {
                // Capture the editable draft on the calling thread, before
                // waiting for admission. Do not enumerate it after an await.
                var request = CreateGrpcSettings(Settings);
                await settingsSequence.RunAsync(async budget =>
                {
                    _ = await InvokeAsync(token => client.SetSettingsAsync(request, cancellationToken: token), budget).ConfigureAwait(false);
                }).ConfigureAwait(false);
            }
            else if (typeof(T) == typeof(List<ApplicationRulesModel>))
            {
                await rulesState.SaveAsync(SendAppRulesAsync).ConfigureAwait(false);
            }
            else
            {
                throw new InvalidCastException($"Type not found: {typeof(T)}");
            }
        }

        public void Load<T>() => LoadAsync<T>().GetAwaiter().GetResult();

        public async Task LoadAsync<T>()
        {
            if (typeof(T) == typeof(SettingsModel))
            {
                await settingsSequence.RunAsync(async budget =>
                {
                    var resp = await InvokeAsync(token => client.GetSettingsAsync(new Empty(), cancellationToken: token), budget).ConfigureAwait(false);
                    Settings = CreateSettingsFromGrpc(resp);
                }).ConfigureAwait(false);
            }
            else if (typeof(T) == typeof(List<ApplicationRulesModel>))
            {
                await rulesState.ReloadAsync(async budget =>
                {
                    var resp = await InvokeAsync(token => client.GetAppRulesSettingsAsync(new Empty(), cancellationToken: token), budget).ConfigureAwait(false);
                    var appRules = new List<ApplicationRulesModel>();
                    foreach (var item in resp.AppRules)
                        appRules.Add(new ApplicationRulesModel(item.AppName, (Models.Enums.AppRules)((int)item.Rule)));
                    return appRules;
                }).ConfigureAwait(false);
            }
            else
            {
                throw new InvalidCastException($"Type not found: {typeof(T)}");
            }
        }

        public Task<List<ApplicationRulesModel>> EditAppRulesAsync(Func<List<ApplicationRulesModel>, bool> edit) =>
            rulesState.EditAsync(edit, SendAppRulesAsync);

        private async Task SendAppRulesAsync(List<ApplicationRulesModel> rules, TimeSpan budget)
        {
            var request = new AppRulesSettings();
            foreach (var item in rules)
            {
                request.AppRules.Add(new AppRulesDataModel
                {
                    AppName = item.AppName,
                    Rule = (Common.Proto.Settings.AppRules)((int)item.Rule)
                });
            }
            _ = await InvokeAsync(token => client.SetAppRulesSettingsAsync(request, cancellationToken: token), budget).ConfigureAwait(false);
        }

        #region helpers

        private SettingsDataModel CreateGrpcSettings(SettingsModel settings)
        {
            return new SettingsDataModel()
            {
                SavedUrl = settings.SavedURL,
                ProcessMonitorAlogorithm = (ProcessMonitorRule)((int)settings.ProcessMonitorAlgorithm),
                WallpaperArrangement = (WallpaperArrangementRule)settings.WallpaperArrangement,
                ScreensaverArrangement = (WallpaperArrangementRule)settings.ScreensaverArragement,
                ScreensaverType = (ScreensaverTypeRule)settings.ScreensaverType,
                SelectedDisplay = new GetScreensResponse()
                {
                    DeviceId = settings.SelectedDisplay.DeviceId,
                    DeviceName = settings.SelectedDisplay.DeviceName,
                    DisplayName = settings.SelectedDisplay.DisplayName,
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
                Startup = settings.Startup,
                IsFirstRun = settings.IsFirstRun,
                ControlPanelOpened = settings.ControlPanelOpened,
                AppFocusPause = (Common.Proto.Settings.AppRules)((int)settings.AppFocusPause),
                AppFullscreenPause = (Common.Proto.Settings.AppRules)((int)settings.AppFullscreenPause),
                BatteryPause = (Common.Proto.Settings.AppRules)((int)settings.BatteryPause),
                VideoPlayer = (MediaPlayer)((int)settings.VideoPlayer),
                VideoPlayerHwAccel = settings.VideoPlayerHwAccel,
                WebBrowser = (WebBrowser)((int)settings.WebBrowser),
                GifPlayer = (GifPlayer)((int)settings.GifPlayer),
                PicturePlayer = (PicturePlayer)((int)settings.PicturePlayer),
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
                RemoteDesktopPause = (Common.Proto.Settings.AppRules)settings.RemoteDesktopPause,
                PowerSaveModePause = (Common.Proto.Settings.AppRules)settings.PowerSaveModePause,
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
                ApplicationThemeBackground = (Common.Proto.Settings.AppThemeBackground)settings.ApplicationThemeBackground,
                ApplicationThemeBackgroundPath = settings.ApplicationThemeBackgroundPath,
                ThemeBundleVersion = settings.ThemeBundleVersion,
                ScreensaverPluginNotify = settings.IsScreensaverPluginNotify,
                ScreensaverVolumeGlobal = settings.ScreensaverGlobalVolume,
                ScreensaverFadeIn = settings.ScreensaverFadeIn,
                VideoTargetColorSpaceMode = (TargetColorSpaceMode)settings.VideoTargetColorSpaceMode,
                VisualizerAudioDeviceId = settings.VisualizerAudioDeviceId,
                DisplayAudioOutput = (Common.Proto.Settings.DisplayAudioMode)((int)settings.DisplayAudioOutput),
                SelectedAudioOutputDisplay = new GetScreensResponse()
                {
                    DeviceId = settings.SelectedAudioOutputDisplay.DeviceId,
                    DeviceName = settings.SelectedAudioOutputDisplay.DeviceName,
                    DisplayName = settings.SelectedAudioOutputDisplay.DisplayName,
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
        }

        private SettingsModel CreateSettingsFromGrpc(SettingsDataModel settings)
        {
            return new SettingsModel()
            {
                SavedURL = settings.SavedUrl,
                ProcessMonitorAlgorithm = (ProcessMonitorAlgorithm)((int)settings.ProcessMonitorAlogorithm),
                ScreensaverArragement = (WallpaperArrangement)settings.ScreensaverArrangement,
                ScreensaverType = (ScreensaverType)settings.ScreensaverType,
                SelectedDisplay = new DisplayMonitor()
                {
                    DeviceId = settings.SelectedDisplay.DeviceId,
                    DisplayName = settings.SelectedDisplay.DisplayName,
                    DeviceName = settings.SelectedDisplay.DeviceName,
                    HMonitor = new IntPtr(settings.SelectedDisplay.HMonitor),
                    IsPrimary = settings.SelectedDisplay.IsPrimary,
                    Index = settings.SelectedDisplay.Index,                  
                    Bounds = new System.Drawing.Rectangle(
                        settings.SelectedDisplay.Bounds.X,
                        settings.SelectedDisplay.Bounds.Y,
                        settings.SelectedDisplay.Bounds.Width,
                        settings.SelectedDisplay.Bounds.Height),
                    WorkingArea = new System.Drawing.Rectangle(
                        settings.SelectedDisplay.WorkingArea.X,
                        settings.SelectedDisplay.WorkingArea.Y,
                        settings.SelectedDisplay.WorkingArea.Width,
                        settings.SelectedDisplay.WorkingArea.Height),
                },
                WallpaperArrangement = (WallpaperArrangement)((int)settings.WallpaperArrangement),
                AppVersion = settings.AppVersion,
                AppPreviousVersion = settings.AppPreviousVersion,
                Startup = settings.Startup,
                IsFirstRun = settings.IsFirstRun,
                ControlPanelOpened = settings.ControlPanelOpened,
                AppFocusPause = (Models.Enums.AppRules)((int)settings.AppFocusPause),
                AppFullscreenPause = (Models.Enums.AppRules)((int)settings.AppFullscreenPause),
                BatteryPause = (Models.Enums.AppRules)((int)settings.BatteryPause),
                VideoPlayer = (LivelyMediaPlayer)((int)settings.VideoPlayer),
                VideoPlayerHwAccel = settings.VideoPlayerHwAccel,
                WebBrowser = (LivelyWebBrowser)((int)settings.WebBrowser),
                GifPlayer = (LivelyGifPlayer)((int)settings.GifPlayer),
                PicturePlayer = (LivelyPicturePlayer)((int)settings.PicturePlayer),
                WallpaperWaitTime = settings.WallpaperWaitTime,
                ProcessTimerInterval = settings.ProcessTimerInterval,
                StreamQuality = (Models.Enums.StreamQualitySuggestion)((int)settings.StreamQuality),
                LivelyZipGenerate = settings.LivelyZipGenerate,
                ScalerVideo = (WallpaperScaler)((int)settings.ScalerVideo),
                ScalerGif = (WallpaperScaler)((int)settings.ScalerGif),
                GifCapture = settings.GifCapture,
                MultiFileAutoImport = settings.MultiFileAutoImport,
                SafeShutdown = settings.SafeShutdown,
                IsRestart = settings.IsRestart,
                InputForward = (Models.Enums.InputForwardMode)settings.InputForward,
                MouseInputMovAlways = settings.MouseInputMovAlways,
                TileSize = settings.TileSize,
                UIMode = (LivelyGUIState)((int)settings.LivelyGuiRendering),
                WallpaperDir = settings.WallpaperDir,
                WallpaperDirMoveExistingWallpaperNewDir = settings.WallpaperDirMoveExistingWallpaperNewDir,
                SysTrayIcon = settings.SysTrayIcon,
                WebDebugPort = settings.WebDebugPort,
                AutoDetectOnlineStreams = settings.AutoDetectOnlineStreams,
                ExtractStreamMetaData = settings.ExtractStreamMetaData,
                WallpaperBundleVersion = settings.WallpaperBundleVersion,
                AudioVolumeGlobal = settings.AudioVolumeGlobal,
                AudioOnlyOnDesktop = settings.AudioOnlyOnDesktop,
                WallpaperScaling = (WallpaperScaler)settings.WallpaperScaling,
                CefDiskCache = settings.CefDiskCache,
                DebugMenu = settings.DebugMenu,
                IsBetaOptIn = settings.TestBuild,
                ApplicationTheme = (Models.Enums.AppTheme)settings.ApplicationTheme,
                RemoteDesktopPause = (Models.Enums.AppRules)settings.RemoteDesktopPause,
                PowerSaveModePause = (Models.Enums.AppRules)settings.PowerSaveModePause,
                LockScreenAutoWallpaper = settings.LockScreenAutoWallpaper,
                DesktopAutoWallpaper = settings.DesktopAutoWallpaper,
                SystemTaskbarTheme = (Models.Enums.TaskbarTheme)settings.SystemTaskbarTheme,
                ScreensaverIdleDelay = (Models.Enums.ScreensaverIdleTime)((int)settings.ScreensaverIdleWait),
                ScreensaverOledWarning = settings.ScreensaverOledWarning,
                ScreensaverEmptyScreenShowBlack = settings.ScreensaverEmptyScreenShowBlack,
                ScreensaverLockOnResume = settings.ScreensaverLockOnResume,
                Language = settings.Language,
                KeepAwakeUI = settings.KeepAwakeUi,
                DisplayPauseSettings = (DisplayPause)settings.DisplayPauseSettings,
                RememberSelectedScreen = settings.RememberSelectedScreen,
                IsUpdated = settings.Updated,
                IsUpdatedNotify = settings.UpdatedNotify,
                ApplicationThemeBackground = (Models.Enums.AppThemeBackground)settings.ApplicationThemeBackground,
                ApplicationThemeBackgroundPath = settings.ApplicationThemeBackgroundPath,
                ThemeBundleVersion = settings.ThemeBundleVersion,
                IsScreensaverPluginNotify = settings.ScreensaverPluginNotify,
                ScreensaverGlobalVolume = settings.ScreensaverVolumeGlobal,
                ScreensaverFadeIn = settings.ScreensaverFadeIn,
                VideoTargetColorSpaceMode = (TargetColorspaceHintMode)settings.VideoTargetColorSpaceMode,
                VisualizerAudioDeviceId = settings.VisualizerAudioDeviceId,
                DisplayAudioOutput = (Models.Enums.DisplayAudioMode)settings.DisplayAudioOutput,
                SelectedAudioOutputDisplay = new DisplayMonitor()
                {
                    DeviceId = settings.SelectedAudioOutputDisplay.DeviceId,
                    DisplayName = settings.SelectedAudioOutputDisplay.DisplayName,
                    DeviceName = settings.SelectedAudioOutputDisplay.DeviceName,
                    HMonitor = new IntPtr(settings.SelectedAudioOutputDisplay.HMonitor),
                    IsPrimary = settings.SelectedAudioOutputDisplay.IsPrimary,
                    Index = settings.SelectedAudioOutputDisplay.Index,
                    Bounds = new System.Drawing.Rectangle(
                        settings.SelectedAudioOutputDisplay.Bounds.X,
                        settings.SelectedAudioOutputDisplay.Bounds.Y,
                        settings.SelectedAudioOutputDisplay.Bounds.Width,
                        settings.SelectedAudioOutputDisplay.Bounds.Height),
                    WorkingArea = new System.Drawing.Rectangle(
                        settings.SelectedAudioOutputDisplay.WorkingArea.X,
                        settings.SelectedAudioOutputDisplay.WorkingArea.Y,
                        settings.SelectedAudioOutputDisplay.WorkingArea.Width,
                        settings.SelectedAudioOutputDisplay.WorkingArea.Height),
                },
                IsRestartAfterLockscreen = settings.RestartAfterLockscreen,
            };
        }

        #endregion //helpers
    }
}