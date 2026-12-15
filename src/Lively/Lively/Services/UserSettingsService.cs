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
        private readonly ProtectedJsonStorage<List<WallpaperLayoutModel>> wallpaperLayoutStorage = new(Constants.CommonPaths.WallpaperLayoutPath);

        public UserSettingsService(IDisplayManager displayManager)
        {
            this.displayManager = displayManager;

            Load<SettingsModel>();
            Load<List<ApplicationRulesModel>>();
            Load<List<WallpaperLayoutModel>>();

            // Fallback incase player plugin is changed/missing.
            Settings.VideoPlayer = GetAvailableVideoPlayerOrDefault(Settings.VideoPlayer);
            Settings.GifPlayer = GetAvailableGifPlayerOrDefault(Settings.GifPlayer);
            Settings.WebBrowser = GetAvailableWebPlayerOrDefault(Settings.WebBrowser);
            Settings.PicturePlayer = GetAvailablePicturePlayerOrDefault(Settings.PicturePlayer);
            // Fallback incase display disconnected or not set.
            Settings.SelectedAudioOutputDisplay = ResolveDisplay(Settings.SelectedAudioOutputDisplay);
            Settings.SelectedDisplay = ResolveDisplay(Settings.SelectedDisplay);

            // Previous installed version is different from current instance.  
            if (!Settings.AppVersion.Equals(Assembly.GetExecutingAssembly().GetName().Version.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                Settings.AppPreviousVersion = Settings.AppVersion;
                Settings.AppVersion = Assembly.GetExecutingAssembly().GetName().Version.ToString();
                Settings.IsUpdated = true;
                // This flag is set to false once UI program closes after notifying user.
                Settings.IsUpdatedNotify = true;
                // Save the new AppVersion.
                Save<SettingsModel>();
            }
            else if (Settings.IsUpdated)
            {
                // IsUpdated is set only once after each update.
                Settings.IsUpdated = false;
                Save<SettingsModel>();
            }

            // Reject unsupported language.
            Settings.Language = Languages.SupportedLanguages.FirstOrDefault(x => x.Code == Settings.Language)?.Code ?? string.Empty;
        }

        public SettingsModel Settings => settingsStorage.Current;
        public (SettingsModel Before, SettingsModel After) UpdateSettings(Action<SettingsModel> change) => settingsStorage.Update(change);
        public List<ApplicationRulesModel> AppRules => appRulesStorage.GetSnapshot();
        public void ReplaceAppRules(IEnumerable<ApplicationRulesModel> rules) => appRulesStorage.Replace(rules);
        public List<WallpaperLayoutModel> WallpaperLayout { get; private set; }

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
                wallpaperLayoutStorage.Save(WallpaperLayout);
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
                WallpaperLayout = LoadDocument(wallpaperLayoutStorage, () => new List<WallpaperLayoutModel>());
            }
            else
            {
                throw new InvalidCastException($"Type not found: {typeof(T)}");
            }
        }

        private static T LoadDocument<T>(ProtectedJsonStorage<T> storage, Func<T> createDefault)
        {
            var value = storage.LoadOrCreate(createDefault);
            if (storage.LastRecoveryMessage is string message)
                Logger.Warn(message);
            return value;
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
