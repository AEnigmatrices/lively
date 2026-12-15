using System.Drawing;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Lively.Common.Helpers.Storage;
using Lively.Models;
using Lively.Models.Enums;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using Legacy = Newtonsoft.Json.JsonConvert;

namespace Lively.Tests.Contracts;

// Characterization only. These options are NOT registered in production.
[TestClass]
public sealed class SerializerComparisonTests
{
    private static JsonSerializerOptions CompatibilityOptions() => new()
    {
        PropertyNameCaseInsensitive = true,
        IncludeFields = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        WriteIndented = true
    };

    private static string Fixture(string folder, string name) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", folder, name);

    private static void AssertSameShape<T>(T value, JsonSerializerOptions? options = null)
    {
        var legacy = JToken.Parse(Legacy.SerializeObject(value));
        var modern = JToken.Parse(JsonSerializer.Serialize(value, options));
        Assert.IsTrue(JToken.DeepEquals(legacy, modern), $"Different JSON shape for {typeof(T).Name}");
    }

    [TestMethod]
    public void WallpaperMetadataFixtureHasEquivalentSemanticShape()
    {
        var path = Fixture("Wallpaper", "LivelyInfo.json");
        var original = JsonStorage<LivelyInfoModel>.LoadData(path);
        var modern = JsonSerializer.Deserialize<LivelyInfoModel>(File.ReadAllText(path), CompatibilityOptions())!;
        Assert.IsTrue(JToken.DeepEquals(JObject.FromObject(original), JObject.FromObject(modern)));
        AssertSameShape(original, CompatibilityOptions());
        var legacyRoundTrip = Legacy.DeserializeObject<LivelyInfoModel>(
            JsonSerializer.Serialize(modern, CompatibilityOptions()))!;
        Assert.AreEqual(original.Title, legacyRoundTrip.Title);
        Assert.AreEqual(original.FileName, legacyRoundTrip.FileName);
        CollectionAssert.AreEqual(original.Tags, legacyRoundTrip.Tags);
        Assert.IsNull(legacyRoundTrip.Arguments);
        Assert.AreEqual(original.Type, legacyRoundTrip.Type);
    }

    [TestMethod]
    public void MinimalMetadataRetainsConstructorDefaultsAndNulls()
    {
        const string input = """{"Title":"Minimal","FileName":"index.html"}""";
        var legacy = Legacy.DeserializeObject<LivelyInfoModel>(input)!;
        var modern = JsonSerializer.Deserialize<LivelyInfoModel>(input, CompatibilityOptions())!;
        Assert.AreEqual(WallpaperType.web, modern.Type);
        Assert.AreEqual(legacy.AppVersion, modern.AppVersion);
        Assert.IsFalse(modern.IsAbsolutePath);
        Assert.IsNull(modern.Thumbnail);
        AssertSameShape(modern, CompatibilityOptions());
    }

    [TestMethod]
    public void CaseCommentsTrailingCommaAndQuotedNumberNeedExplicitOptions()
    {
        const string input = """{/* legacy */"title":"Synthetic","filename":"index.html","version":"7",}""";
        var legacy = Legacy.DeserializeObject<LivelyInfoModel>(input)!;
        Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize<LivelyInfoModel>(input));
        var modern = JsonSerializer.Deserialize<LivelyInfoModel>(input, CompatibilityOptions())!;
        Assert.AreEqual(legacy.Title, modern.Title);
        Assert.AreEqual(legacy.FileName, modern.FileName);
        Assert.AreEqual(legacy.Version, modern.Version);
        Assert.AreEqual(7, modern.Version);
    }

    [TestMethod]
    public void LegacyNamedEnumIsNotAcceptedByNumericCompatibilityOptions()
    {
        const string input = """{"Type":"web","FileName":"index.html"}""";
        Assert.AreEqual(WallpaperType.web, Legacy.DeserializeObject<LivelyInfoModel>(input)!.Type);
        Assert.ThrowsExactly<JsonException>(() =>
            JsonSerializer.Deserialize<LivelyInfoModel>(input, CompatibilityOptions()));
    }

    [TestMethod]
    public void ApplicationRulesPreserveOrderNumericEnumsAndNulls()
    {
        var rules = new List<ApplicationRulesModel>
        {
            new("synthetic.exe", AppRules.pause),
            new("synthetic.exe", AppRules.ignore),
            new(null, AppRules.kill)
        };
        AssertSameShape(rules, CompatibilityOptions());
        var restored = JsonSerializer.Deserialize<List<ApplicationRulesModel>>(
            Legacy.SerializeObject(rules), CompatibilityOptions())!;
        CollectionAssert.AreEqual(rules.Select(x => x.AppName).ToArray(), restored.Select(x => x.AppName).ToArray());
        CollectionAssert.AreEqual(rules.Select(x => x.Rule).ToArray(), restored.Select(x => x.Rule).ToArray());
    }

    [TestMethod]
    public void MusicExclusionRulesPreservePathsOrderAndNulls()
    {
        var rules = new List<AppMusicExclusionRuleModel>
        {
            new("ไทย 日本語", @"C:\Synthetic Fixture\app.exe"),
            new("duplicate", null),
            new("duplicate", @"C:\Other\app.exe")
        };
        AssertSameShape(rules, CompatibilityOptions());
        var restored = JsonSerializer.Deserialize<List<AppMusicExclusionRuleModel>>(
            Legacy.SerializeObject(rules), CompatibilityOptions())!;
        CollectionAssert.AreEqual(rules.Select(x => x.AppName).ToArray(), restored.Select(x => x.AppName).ToArray());
        CollectionAssert.AreEqual(rules.Select(x => x.AppPath).ToArray(), restored.Select(x => x.AppPath).ToArray());
    }

    [TestMethod]
    public void ThemeRuntimeOnlyMembersAreNotIgnoredByModernDefaults()
    {
        var theme = new ThemeModel
        {
            File = "picture.png", Preview = "picture.png", Type = ThemeType.picture,
            DirectoryPath = @"C:\Synthetic Fixture\theme", IsEditable = true
        };
        var legacy = JObject.Parse(Legacy.SerializeObject(theme));
        var modern = JObject.Parse(JsonSerializer.Serialize(theme, CompatibilityOptions()));
        Assert.IsFalse(legacy.ContainsKey("DirectoryPath"));
        Assert.IsFalse(legacy.ContainsKey("IsEditable"));
        Assert.AreEqual(theme.DirectoryPath, modern["DirectoryPath"]!.Value<string>());
        Assert.IsTrue(modern["IsEditable"]!.Value<bool>());
    }

    [TestMethod]
    public void LayoutAliasIsNotRecognizedByModernDefaults()
    {
        const string input = """{"LivelyScreen":{"DeviceId":"synthetic-monitor"},"LivelyInfoPath":"synthetic"}""";
        var legacy = Legacy.DeserializeObject<WallpaperLayoutModel>(input)!;
        var modern = JsonSerializer.Deserialize<WallpaperLayoutModel>(input, CompatibilityOptions())!;
        Assert.AreEqual("synthetic-monitor", legacy.Display.DeviceId);
        Assert.IsNull(modern.Display);
        Assert.AreEqual(legacy.LivelyInfoPath, modern.LivelyInfoPath);
        var empty = new WallpaperLayoutModel(null, "synthetic");
        Assert.IsTrue(JObject.Parse(Legacy.SerializeObject(empty)).ContainsKey("LivelyScreen"));
        Assert.IsTrue(JObject.Parse(JsonSerializer.Serialize(empty, CompatibilityOptions())).ContainsKey("Display"));
    }

    [TestMethod]
    public void LegacySettingsGeometryStringRequiresAdaptation()
    {
        var path = Fixture("Settings", "legacy-settings.json");
        var legacy = JsonStorage<SettingsModel>.LoadData(path);
        Assert.AreEqual(new Rectangle(-1920, 0, 1920, 1080), legacy.SelectedDisplay.Bounds);
        Assert.ThrowsExactly<JsonException>(() =>
            JsonSerializer.Deserialize<SettingsModel>(File.ReadAllText(path), CompatibilityOptions()));
    }

    [TestMethod]
    public void NativeMonitorHandleIsNotSupportedByModernDefaultConverter()
    {
        var display = new DisplayMonitor { DeviceId = "synthetic", HMonitor = new IntPtr(123) };
        Assert.ThrowsExactly<NotSupportedException>(() => JsonSerializer.Serialize(display, CompatibilityOptions()));
    }

    [TestMethod]
    public void LegacyUtf16FileNeedsTextDecodingBeforeModernParser()
    {
        var dir = Directory.CreateTempSubdirectory("lively-serializer-");
        try
        {
            var path = Path.Combine(dir.FullName, "metadata.json");
            File.WriteAllText(path, """{"Title":"ไทย 日本語","FileName":"index.html"}""", Encoding.Unicode);
            var before = File.ReadAllBytes(path);
            var legacy = JsonStorage<LivelyInfoModel>.LoadData(path);
            using (var stream = File.OpenRead(path))
                Assert.ThrowsExactly<JsonException>(() =>
                    JsonSerializer.Deserialize<LivelyInfoModel>(stream, CompatibilityOptions()));
            var modern = JsonSerializer.Deserialize<LivelyInfoModel>(File.ReadAllText(path), CompatibilityOptions())!;
            Assert.AreEqual(legacy.Title, modern.Title);
            CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
        }
        finally { dir.Delete(true); }
    }
}
