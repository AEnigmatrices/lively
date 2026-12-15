using Lively.Common;
using Lively.Common.Helpers.Storage;
using Lively.Common.Services;
using Lively.Core.Display;
using Lively.Models;
using Lively.Models.Enums;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace Lively.Services
{
    public class UserSettingsService : IUserSettingsService
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
        private readonly IDisplayManager displayManager;
        private readonly SettingsDocumentStore settingsStorage = new(Constants.CommonPaths.UserSettingsPath);
        private readonly ApplicationRulesStore appRulesStorage = new(Constants.CommonPaths.AppRulesPath);
        private readonly WallpaperLayoutStore wallpaperLayoutStorage = new(Constants.CommonPaths.WallpaperLayoutPath);

        public UserSettingsService(IDisplayManager displayManager)
        {
            this.displayManager = displayManager;

            Load<SettingsModel>();
            Load<List<ApplicationRulesModel>>();
            Load<List<WallpaperLayoutModel>>();

            // Preserve startup normalization and existing version-save order.
            UpdateRuntimeSettings(settings =>
            {
                settings.VideoPlayer = GetAvailableVideoPlayerOrDefault(settings.VideoPlayer);
                settings.GifPlayer = GetAvailableGifPlayerOrDefault(settings.GifPlayer);
                settings.WebBrowser = GetAvailableWebPlayerOrDefault(settings.WebBrowser);
                settings.PicturePlayer = GetAvailablePicturePlayerOrDefault(settings.PicturePlayer);
                settings.SelectedAudioOutputDisplay = ResolveDisplay(settings.SelectedAudioOutputDisplay);
                settings.SelectedDisplay = ResolveDisplay(settings.SelectedDisplay);
            });

            var version = Assembly.GetExecutingAssembly().GetName().Version.ToString();
            if (!Settings.AppVersion.Equals(version, StringComparison.OrdinalIgnoreCase))
            {
                UpdateSettings(settings =>
                {
                    settings.AppPreviousVersion = settings.AppVersion;
                    settings.AppVersion = version;
                    settings.IsUpdated = true;
                    settings.IsUpdatedNotify = true;
                });
            }
            else if (Settings.IsUpdated)
            {
                UpdateSettings(settings => settings.IsUpdated = false);
            }

            // Language normalization follows any version save, as before.
            UpdateRuntimeSettings(settings =>
                settings.Language = Languages.SupportedLanguages.FirstOrDefault(x => x.Code == settings.Language)?.Code ?? string.Empty);
        }

        public SettingsModel Settings => settingsStorage.Current;
        public (SettingsModel Before, SettingsModel After) UpdateSettings(Action<SettingsModel> change) => settingsStorage.Update(change);
        public void UpdateRuntimeSettings(Action<SettingsModel> change) => settingsStorage.UpdateRuntime(change);
        public List<ApplicationRulesModel> AppRules => appRulesStorage.GetSnapshot();
        public void ReplaceAppRules(IEnumerable<ApplicationRulesModel> rules) => appRulesStorage.Replace(rules);
        public List<WallpaperLayoutModel> WallpaperLayout => wallpaperLayoutStorage.GetSnapshot();
        public void ReplaceWallpaperLayout(IEnumerable<WallpaperLayoutModel> layout) => wallpaperLayoutStorage.Replace(layout);

        public void Save<T>()
        {
            if (typeof(T) == typeof(SettingsModel))
            {
                settingsStorage.SaveCurrent();
            }
            else if (typeof(T) == typeof(List<ApplicationRulesModel>))
            {
                appRulesStorage.SaveCurrent();
            }
            else if (typeof(T) == typeof(List<WallpaperLayoutModel>))
            {
                wallpaperLayoutStorage.SaveCurrent();
            }
            else
            {
                throw new InvalidCastException($"Type not found: {typeof(T)}");
            }
        }

        public void Load<T>()
        {
            if (typeof(T) == typeof(SettingsModel))
            {
                if (settingsStorage.Reload() is string message)
                    Logger.Warn(message);
            }
            else if (typeof(T) == typeof(List<ApplicationRulesModel>))
            {
                if (appRulesStorage.Reload() is string message)
                    Logger.Warn(message);
            }
            else if (typeof(T) == typeof(List<WallpaperLayoutModel>))
            {
                if (wallpaperLayoutStorage.Reload() is string message)
                    Logger.Warn(message);
            }
            else
            {
                throw new InvalidCastException($"Type not found: {typeof(T)}");
            }
        }

        private static LivelyMediaPlayer GetAvailableVideoPlayerOrDefault(LivelyMediaPlayer mp)
        {
            var isAvailable  = mp switch
            {
                LivelyMediaPlayer.libvlc => false, //depreciated
                LivelyMediaPlayer.libmpv => false, //depreciated
                LivelyMediaPlayer.wmf => File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Constants.PlayerPartialPaths.WmfPath)),
                LivelyMediaPlayer.libvlcExt => File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Constants.PlayerPartialPaths.LibVlcPath)),
                LivelyMediaPlayer.libmpvExt => false, //depreciated
                LivelyMediaPlayer.mpv => File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Constants.PlayerPartialPaths.MpvPath)),
                LivelyMediaPlayer.vlc => File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Constants.PlayerPartialPaths.VlcPath)),
                _ => false,
            };
            // Assume default is always available.
            return isAvailable ? mp : Constants.AppDefaults.VideoPlayer;
        }

        private static LivelyGifPlayer GetAvailableGifPlayerOrDefault(LivelyGifPlayer gp)
        {
            var isAvailable = gp switch
            {
                LivelyGifPlayer.win10Img => false, //xaml island
                LivelyGifPlayer.libmpvExt => false, //depreciated
                LivelyGifPlayer.mpv => File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Constants.PlayerPartialPaths.MpvPath)),
                LivelyGifPlayer.libvlcExt => File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Constants.PlayerPartialPaths.LibVlcPath)),
                _ => false,
            };
            return isAvailable ? gp : Constants.AppDefaults.GifPlayer;
        }

        private static LivelyPicturePlayer GetAvailablePicturePlayerOrDefault(LivelyPicturePlayer pp)
        {
            var isAvailable = pp switch
            {
                LivelyPicturePlayer.picture => false,
                LivelyPicturePlayer.winApi => false,
                LivelyPicturePlayer.mpv => File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Constants.PlayerPartialPaths.MpvPath)),
                LivelyPicturePlayer.wmf => false,
                _ => false,
            };
            return isAvailable ? pp : Constants.AppDefaults.PicturePlayer;
        }

        private static LivelyWebBrowser GetAvailableWebPlayerOrDefault(LivelyWebBrowser wp)
        {
            var isAvailable = wp switch
            {
                LivelyWebBrowser.cef => File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Constants.PlayerPartialPaths.CefSharpPath)),
                LivelyWebBrowser.webview2 => File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Constants.PlayerPartialPaths.WebView2Path)),
                _ => false,
            };
            return isAvailable ? wp : Constants.AppDefaults.WebBrowser;
        }

        private DisplayMonitor ResolveDisplay(DisplayMonitor current)
        {
            return current != null
                ? displayManager.DisplayMonitors.FirstOrDefault(x => x.Equals(current)) ?? displayManager.PrimaryDisplayMonitor
                : displayManager.PrimaryDisplayMonitor;
        }
    }
}
