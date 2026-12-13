using Lively.Common.Services;
using Lively.Models.Enums;
using Microsoft.Windows.Globalization;
using System;
using System.Globalization;
using System.IO;
using Microsoft.Windows.ApplicationModel.Resources;

namespace Lively.UI.WinUI.Services
{
    //Ref: https://docs.microsoft.com/en-us/windows/uwp/app-resources/localize-strings-ui-manifest
    public class ResourceService : IResourceService
    {
        public event EventHandler<string> CultureChanged;
        private readonly ResourceManager resourceManager;
        private readonly ResourceMap resourceMap;

        public ResourceService()
        {
            // Unpackaged Windows App SDK builds emit an application-named PRI.
            // Resolve it beside the executable, not relative to the working directory.
            var priPath = Path.Combine(AppContext.BaseDirectory, typeof(ResourceService).Assembly.GetName().Name + ".pri");
            resourceManager = new ResourceManager(priPath);
            resourceMap = resourceManager.MainResourceMap.GetSubtree("Resources");
        }

        public string GetString(string resource)
        {
            // Use a fresh context so language changes are reflected in subsequent lookups.
            var context = resourceManager.CreateResourceContext();
            var language = ApplicationLanguages.PrimaryLanguageOverride;
            if (!string.IsNullOrEmpty(language))
                context.QualifierValues["Language"] = language;

            return resourceMap.TryGetValue(resource, context)?.ValueAsString ?? string.Empty;
        }

        public string GetString(WallpaperType type)
        {
            return type switch
            {
                WallpaperType.app => GetString("TextApplication"),
                WallpaperType.unity => "Unity",
                WallpaperType.godot => "Godot",
                WallpaperType.unityaudio => "Unity",
                WallpaperType.bizhawk => "Bizhawk",
                WallpaperType.web => GetString("Website/Header"),
                WallpaperType.webaudio => GetString("AudioGroup/Header"),
                WallpaperType.url => GetString("Website/Header"),
                WallpaperType.video => GetString("TextVideo"),
                WallpaperType.gif => "Gif",
                WallpaperType.videostream => GetString("TextWebStream"),
                WallpaperType.picture => GetString("TextPicture"),
                //WallpaperType.heic => "HEIC",
                _ => GetString("TextError"),
            };
        }

        public void SetCulture(string name)
        {
            CultureInfo culture;
            try
            {
                culture = string.IsNullOrEmpty(name) ?
                    CultureInfo.CurrentUICulture : new CultureInfo(name);
            }
            catch
            {
                // Invalid culture, just keep using system default.
                return;
            }

            // Setting is persisted between sessions (?.)
            // Ref: https://learn.microsoft.com/en-us/uwp/api/windows.globalization.applicationlanguages.primarylanguageoverride?view=winrt-26100
            if (string.Equals(culture.Name, ApplicationLanguages.PrimaryLanguageOverride, StringComparison.OrdinalIgnoreCase))
                return;

            // Issues:
            // Setting String.Empty (default) is giving error.
            // ApplicationLanguages.Languages list is not ordered, ref: https://github.com/microsoft/microsoft-ui-xaml/issues/10075
            ApplicationLanguages.PrimaryLanguageOverride = culture.Name;

            CultureChanged?.Invoke(this, culture.Name);
        }

        public void SetSystemDefaultCulture()
        {
            SetCulture(string.Empty);
        }
    }
}
