using Lively.Common;
using Lively.Common.Helpers.Archive;
using Lively.Common.Services;
using Lively.Models;
using Lively.Views;
using System;
using System.IO;

namespace Lively
{
    public class AppInitializer
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
        private readonly IUserSettingsService userSettings;

        public AppInitializer(IUserSettingsService userSettings)
        {
            this.userSettings = userSettings;
        }

        public void Run()
        {
            // Do not silently relocate or rewrite an unsupported library.
            StartupStoragePolicy.RequireDefaultLibrary(userSettings.Settings.WallpaperDir);
            StartupStoragePolicy.PrepareForkStorage();

            // Historical automatic cache deletion and version migrations are
            // deliberately suspended until safe recovery is implemented.
            // Bundles are not installed before their provenance is verified.
            if (userSettings.Settings.IsUpdated || userSettings.Settings.IsFirstRun)
            {
                SplashWindow splash = new SplashWindow(0, 500);
                splash.Show();
                try
                {
                    Logger.Info("Automatic asset bundles and legacy migrations are disabled pending verification.");
                    SetupWallpaperDefaults();
                }
                finally { splash.Close(); }
            }
            else
                SetupWallpaperDefaults();
        }

        private static void SetupWallpaperDefaults()
        {
            var assetDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Plugins", "Mpv");
            foreach (var file in new[] { "LivelyProperties.json", "LivelyProperties.loc.json" })
                StartupStoragePolicy.CopyMissingDefault(Path.Combine(assetDir, file), Constants.CommonPaths.TempVideoDir, file);
        }
    }
}
