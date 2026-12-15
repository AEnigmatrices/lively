using Lively.Common;
using Lively.Common.Helpers.Storage;
using Lively.Common.Helpers.Archive;
using Lively.Models;
using System.IO;

namespace Lively.UI.Shared.Factories;

public class AppThemeFactory : IAppThemeFactory
{
    public ThemeModel CreateFromFile(string filePath, string name, string description) =>
        ThemeImportStorage.ImportPicture(Constants.CommonPaths.ThemeDir, filePath, name, description);

    public ThemeModel CreateFromDirectory(string themeDir)
    {
        var metadata = Path.Combine(themeDir, "theme.json");
        if (!File.Exists(metadata))
            throw new FileNotFoundException();

        var theme = JsonStorage<ThemeModel>.LoadData(metadata);
        return new ThemeModel(theme) { File = Path.Combine(themeDir, theme.File), Preview = Path.Combine(themeDir, theme.Preview), IsEditable = true };
    }
}
