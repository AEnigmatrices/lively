using System.Drawing;
using Lively.Common.Helpers.Storage;
using Lively.Models;
using Lively.Models.Enums;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class SettingsContractTests
{
    private static string Fixture(string name) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "Settings", name);

    private static void InTemporaryDirectory(Action<string> action)
    {
        var directory = Directory.CreateTempSubdirectory("lively-contract-");
        try { action(directory.FullName); }
        finally { directory.Delete(recursive: true); }
    }

    [TestMethod]
    [DataRow(typeof(AppRules), "pause,ignore,kill")]
    [DataRow(typeof(WallpaperArrangement), "per,span,duplicate")]
    [DataRow(typeof(WallpaperScaler), "none,fill,uniform,uniformFill,auto")]
    [DataRow(typeof(LivelyMediaPlayer), "wmf,libvlc,libvlcExt,libmpv,libmpvExt,mpv,vlc")]
    [DataRow(typeof(LivelyGifPlayer), "win10Img,libmpvExt,mpv,libvlcExt")]
    [DataRow(typeof(LivelyPicturePlayer), "picture,winApi,mpv,wmf")]
    [DataRow(typeof(LivelyWebBrowser), "cef,webview2")]
    [DataRow(typeof(ProcessMonitorAlgorithm), "foreground,all,gamemode,grid")]
    [DataRow(typeof(DisplayAudioMode), "selection,all")]
    [DataRow(typeof(InputForwardMode), "off,mouse,mousekeyboard")]
    [DataRow(typeof(AppTheme), "Auto,Light,Dark")]
    [DataRow(typeof(AppThemeBackground), "default_mica,default_acrylic,dynamic,custom")]
    public void PersistedEnumNumbersRemainStable(Type enumType, string names)
    {
        var expected = names.Split(',');
        for (var id = 0; id < expected.Length; id++)
            Assert.AreEqual(id, Convert.ToInt32(Enum.Parse(enumType, expected[id])), $"{enumType.Name}.{expected[id]}");
    }

    [TestMethod]
    public void ExistingSettingsPropertyNamesAreSerialized()
    {
        var expected = File.ReadAllLines(Fixture("property-names.txt"));
        var json = JObject.FromObject(new SettingsModel());
        foreach (var name in expected)
            Assert.IsTrue(json.ContainsKey(name), $"Missing historical settings property: {name}");
    }

    [TestMethod]
    public void AbsentSettingsUseEstablishedPlaybackDefaults()
    {
        InTemporaryDirectory(directory =>
        {
            var path = Path.Combine(directory, "settings.json");
            File.WriteAllText(path, "{}");
            var settings = JsonStorage<SettingsModel>.LoadData(path);
            Assert.AreEqual(LivelyMediaPlayer.mpv, settings.VideoPlayer);
            Assert.AreEqual(LivelyGifPlayer.mpv, settings.GifPlayer);
            Assert.AreEqual(LivelyPicturePlayer.mpv, settings.PicturePlayer);
            Assert.AreEqual(LivelyWebBrowser.webview2, settings.WebBrowser);
            Assert.AreEqual(WallpaperArrangement.per, settings.WallpaperArrangement);
            Assert.AreEqual(AppRules.pause, settings.AppFullscreenPause);
            Assert.AreEqual(AppRules.ignore, settings.AppFocusPause);
            Assert.AreEqual(ProcessMonitorAlgorithm.grid, settings.ProcessMonitorAlgorithm);
            Assert.AreEqual(500, settings.ProcessTimerInterval);
            Assert.AreEqual(20000, settings.WallpaperWaitTime);
            Assert.AreEqual(75, settings.AudioVolumeGlobal);
            Assert.IsTrue(settings.VideoPlayerHwAccel);
            Assert.IsNull(settings.SelectedDisplay);
            // Do not freeze startup, application identity, external URLs or default data paths.
        });
    }

    [TestMethod]
    public void HistoricalSettingsFixturePreservesExplicitValues()
    {
        var settings = JsonStorage<SettingsModel>.LoadData(Fixture("legacy-settings.json"));
        Assert.AreEqual("2.0.0.0", settings.AppVersion);
        Assert.AreEqual("th-TH", settings.Language);
        Assert.IsFalse(settings.Startup);
        Assert.AreEqual(23, settings.AudioVolumeGlobal);
        Assert.AreEqual(LivelyMediaPlayer.mpv, settings.VideoPlayer);
        Assert.AreEqual(LivelyGifPlayer.mpv, settings.GifPlayer);
        Assert.AreEqual(LivelyPicturePlayer.mpv, settings.PicturePlayer);
        Assert.AreEqual(LivelyWebBrowser.webview2, settings.WebBrowser);
        Assert.AreEqual(WallpaperArrangement.duplicate, settings.WallpaperArrangement);
        Assert.AreEqual(WallpaperScaler.uniform, settings.WallpaperScaling);
        Assert.AreEqual(AppRules.pause, settings.AppFullscreenPause);
        Assert.AreEqual(AppRules.ignore, settings.AppFocusPause);
        Assert.AreEqual(ProcessMonitorAlgorithm.grid, settings.ProcessMonitorAlgorithm);
        Assert.AreEqual(@"C:\SyntheticLivelyFixture\Library", settings.WallpaperDir);
        Assert.IsNotNull(settings.SelectedDisplay);
        Assert.AreEqual("synthetic-monitor-1", settings.SelectedDisplay.DeviceId);
        Assert.AreEqual(2, settings.SelectedDisplay.Index);
        Assert.AreEqual(new Rectangle(-1920, 0, 1920, 1080), settings.SelectedDisplay.Bounds);
        Assert.AreEqual(new Rectangle(-1920, 0, 1920, 1040), settings.SelectedDisplay.WorkingArea);
        Assert.IsNull(settings.SelectedAudioOutputDisplay);
        Assert.IsNull(settings.ApplicationThemeBackgroundPath);

        // Exercise the production writer as well as the historical-style reader.
        InTemporaryDirectory(directory =>
        {
            var path = Path.Combine(directory, "settings.json");
            JsonStorage<SettingsModel>.StoreData(path, settings);
            var json = JObject.Parse(File.ReadAllText(path));
            var display = (JObject)json["SelectedDisplay"]!;
            Assert.AreEqual(JTokenType.String, display["Bounds"]!.Type);
            Assert.AreEqual(JTokenType.String, display["WorkingArea"]!.Type);
            Assert.AreEqual("-1920, 0, 1920, 1080", display["Bounds"]!.Value<string>());
            Assert.AreEqual("-1920, 0, 1920, 1040", display["WorkingArea"]!.Value<string>());
            var restored = JsonStorage<SettingsModel>.LoadData(path);
            Assert.IsNotNull(restored.SelectedDisplay);
            Assert.AreEqual(settings.SelectedDisplay.Bounds, restored.SelectedDisplay.Bounds);
            Assert.AreEqual(settings.SelectedDisplay.WorkingArea, restored.SelectedDisplay.WorkingArea);
        });
    }

    [TestMethod]
    public void SettingsFileRoundTripPreservesValuesAndExplicitNulls()
    {
        InTemporaryDirectory(directory =>
        {
            var path = Path.Combine(directory, "settings.json");
            var original = new SettingsModel
            {
                AppVersion = "2.0.0.0",
                Language = "th-TH",
                WallpaperDir = Path.Combine(directory, "Synthetic ไทย 日本語"),
                Startup = false,
                AudioVolumeGlobal = 0,
                WallpaperArrangement = WallpaperArrangement.span,
                ApplicationThemeBackgroundPath = null,
                SelectedDisplay = null,
                SelectedAudioOutputDisplay = null
            };
            JsonStorage<SettingsModel>.StoreData(path, original);
            var json = JObject.Parse(File.ReadAllText(path));
            Assert.AreEqual(JTokenType.Null, json["ApplicationThemeBackgroundPath"]!.Type);
            Assert.AreEqual(JTokenType.Null, json["SelectedDisplay"]!.Type);
            Assert.AreEqual(1, json["WallpaperArrangement"]!.Value<int>());
            var restored = JsonStorage<SettingsModel>.LoadData(path);
            Assert.IsTrue(JToken.DeepEquals(JObject.FromObject(original), JObject.FromObject(restored)));
        });
    }

    [TestMethod]
    public void NullDocumentIsRejected()
    {
        InTemporaryDirectory(directory =>
        {
            var path = Path.Combine(directory, "settings.json");
            File.WriteAllText(path, "null");
            Assert.ThrowsExactly<ArgumentNullException>(() => JsonStorage<SettingsModel>.LoadData(path));
            Assert.AreEqual("null", File.ReadAllText(path));
        });
    }

    [TestMethod]
    public void MalformedDocumentIsRejectedWithoutChangingFile()
    {
        InTemporaryDirectory(directory =>
        {
            var path = Path.Combine(directory, "settings.json");
            File.WriteAllText(path, "!");
            Assert.ThrowsExactly<JsonReaderException>(() => JsonStorage<SettingsModel>.LoadData(path));
            Assert.AreEqual("!", File.ReadAllText(path));
        });
    }

    [TestMethod]
    public void MissingDocumentIsNotCreatedByStorageReader()
    {
        InTemporaryDirectory(directory =>
        {
            var path = Path.Combine(directory, "missing.json");
            Assert.ThrowsExactly<FileNotFoundException>(() => JsonStorage<SettingsModel>.LoadData(path));
            Assert.IsFalse(File.Exists(path));
        });
    }

    [TestMethod]
    public void AppRulesPreserveNamesOrderAndNumericRules()
    {
        InTemporaryDirectory(directory =>
        {
            var path = Path.Combine(directory, "rules.json");
            var rules = new List<ApplicationRulesModel>
            {
                new("synthetic-pause", AppRules.pause),
                new("synthetic-ignore", AppRules.ignore),
                new("synthetic-kill", AppRules.kill)
            };
            JsonStorage<List<ApplicationRulesModel>>.StoreData(path, rules);
            var json = JArray.Parse(File.ReadAllText(path));
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, json.Select(item => item["Rule"]!.Value<int>()).ToArray());
            var restored = JsonStorage<List<ApplicationRulesModel>>.LoadData(path);
            CollectionAssert.AreEqual(rules.Select(rule => rule.AppName).ToArray(), restored.Select(rule => rule.AppName).ToArray());
            CollectionAssert.AreEqual(rules.Select(rule => rule.Rule).ToArray(), restored.Select(rule => rule.Rule).ToArray());
        });
    }
}
