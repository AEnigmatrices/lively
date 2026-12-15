using Lively.Common;
using Lively.Common.Helpers.Archive;
using Lively.Models;

namespace Lively.UI.Shared.Factories;

public class AppThemeFactory : IAppThemeFactory
{
    public ThemeModel CreateFromFile(string filePath, string name, string description) =>
        ThemeImportStorage.ImportPicture(Constants.CommonPaths.ThemeDir, filePath, name, description);

    public ThemeModel CreateFromDirectory(string themeDir) =>
        ManagedThemeStorage.ReadManaged(Constants.CommonPaths.ThemeDir, themeDir);

    public ThemeModel CreateFromWallpaper(string wallpaperEntry) =>
        ManagedThemeStorage.ReadEmbedded(WallpaperMetadataPolicy.RequireManagedEntry(wallpaperEntry));
}
