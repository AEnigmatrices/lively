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
        //IWeatherModel WeatherSettings { get; }
        // Detached snapshot; replace through the owner instead of mutating it.
        List<ApplicationRulesModel> AppRules { get; }
        void ReplaceAppRules(IEnumerable<ApplicationRulesModel> rules);
        List<WallpaperLayoutModel> WallpaperLayout { get; }
        void Save<T>();
        void Load<T>();
    }
}
