using Lively.Models;
using System;
using System.Collections.Generic;
using System.Text;

namespace Lively.Common.Services
{
    public interface IUserSettingsService
    {
        SettingsModel Settings { get; }
        (SettingsModel Before, SettingsModel After) UpdateSettings(Action<SettingsModel> change);
        void UpdateRuntimeSettings(Action<SettingsModel> change);
        //IWeatherModel WeatherSettings { get; }
        // Detached snapshot; replace through the owner instead of mutating it.
        List<ApplicationRulesModel> AppRules { get; }
        void ReplaceAppRules(IEnumerable<ApplicationRulesModel> rules);
        // Detached layout and display values, not live display-manager objects.
        List<WallpaperLayoutModel> WallpaperLayout { get; }
        void ReplaceWallpaperLayout(IEnumerable<WallpaperLayoutModel> layout);
        void Save<T>();
        void Load<T>();
    }
}
