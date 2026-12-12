using System.Text.Json;
using System.Xml.Linq;
using Lively.Common;
using Lively.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class ForkIdentityTests
{
    private static string Fixture(string name) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "Identity", name);

    [TestMethod]
    public void SharedIdentityAgreesWithRecordedContract()
    {
        using var contract = JsonDocument.Parse(File.ReadAllText(Fixture("installation-identity.json")));
        var root = contract.RootElement;
        Assert.AreEqual(root.GetProperty("identity").GetString(), ForkIdentity.Prefix);
        Assert.AreEqual(root.GetProperty("dataDirectoryName").GetString(), ForkIdentity.Prefix);
        Assert.AreEqual(root.GetProperty("temporaryDirectoryName").GetString(), ForkIdentity.Prefix);
        Assert.AreEqual(root.GetProperty("startupRegistryValue").GetString(), ForkIdentity.StartupRegistryValue);
        Assert.AreEqual(root.GetProperty("dpapiEntropy").GetString(), ForkIdentity.TokenStoreEntropy);
        Assert.AreEqual(root.GetProperty("startupDefault").GetBoolean(), ForkIdentity.StartupDefault);
    }

    [TestMethod]
    public void ForkRootsAreIndependentOfHistoricalApplication()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Assert.AreEqual(Path.Combine(local, "AEnigmatrices.Lively"), ForkIdentity.DataRoot);
        Assert.AreEqual(Path.Combine(Path.GetTempPath(), "AEnigmatrices.Lively"), ForkIdentity.TemporaryRoot);
        Assert.AreNotEqual(Path.Combine(local, "Lively Wallpaper"), ForkIdentity.DataRoot);
        Assert.AreNotEqual(Path.Combine(Path.GetTempPath(), "Lively Wallpaper"), ForkIdentity.TemporaryRoot);
    }

    [TestMethod]
    public void RuntimePathsUseForkRoots()
    {
        var root = ForkIdentity.DataRoot;
        var temp = ForkIdentity.TemporaryRoot;
        Assert.AreEqual(root, Constants.CommonPaths.AppDataDir);
        foreach (var path in new[] {
            Constants.CommonPaths.LogDir, Constants.CommonPaths.LogDirUI,
            Constants.CommonPaths.TempDir, Constants.CommonPaths.TempCefDir,
            Constants.CommonPaths.TempWebView2Dir, Constants.CommonPaths.TempVideoDir,
            Constants.CommonPaths.AppRulesPath, Constants.CommonPaths.WallpaperLayoutPath,
            Constants.CommonPaths.ScreenSaverLayoutPath, Constants.CommonPaths.UserSettingsPath,
            Constants.CommonPaths.MusicAppExclusionRulesPath, Constants.CommonPaths.WeatherSettingsPath,
            Constants.CommonPaths.ThemeDir, Constants.CommonPaths.TokensPath,
            Constants.CommonPaths.ScreenshotDir, Constants.MachineLearning.BaseDir
        })
            Assert.IsTrue(path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase), path);

        Assert.AreEqual(Path.Combine(temp, "themes"), Constants.CommonPaths.ThemeCacheDir);
        Assert.AreEqual(Path.Combine(temp, "CEF"), Constants.CommonPaths.CefRootCacheDir);
        Assert.AreEqual(Path.Combine(temp, "gallery"), Constants.CommonPaths.GalleryCacheDir);
    }

    [TestMethod]
    public void MissingSettingsDefaultToForkLibraryAndNoAutostart()
    {
        var defaults = JsonConvert.DeserializeObject<SettingsModel>("{}")!;
        Assert.IsFalse(defaults.Startup);
        Assert.AreEqual(Path.Combine(ForkIdentity.DataRoot, "Library"), defaults.WallpaperDir);
        var explicitSettings = JsonConvert.DeserializeObject<SettingsModel>(
            "{\"Startup\":true,\"WallpaperDir\":\"synthetic-library\"}")!;
        Assert.IsTrue(explicitSettings.Startup);
        Assert.AreEqual("synthetic-library", explicitSettings.WallpaperDir);
    }

    [TestMethod]
    [DataRow("core-nlog.config", "logs")]
    [DataRow("ui-nlog.config", "UI")]
    public void EarlyLoggingConfigurationUsesForkIdentity(string config, string folder)
    {
        var xml = XDocument.Load(Fixture(config));
        var target = xml.Descendants().Single(e => e.Name.LocalName == "target" &&
            (string?)e.Attribute("name") == "logfile");
        var fileName = (string?)target.Attribute("fileName");
        Assert.IsNotNull(fileName);
        Assert.IsTrue(fileName.StartsWith("${specialfolder:LocalApplicationData}/" +
            ForkIdentity.Prefix + "/" + folder + "/", StringComparison.Ordinal));
        Assert.IsFalse(fileName.Contains("Lively Wallpaper", StringComparison.Ordinal));
    }
}
