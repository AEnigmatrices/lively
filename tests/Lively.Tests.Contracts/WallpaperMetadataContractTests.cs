using System.Drawing;
using Lively.Common.Extensions;
using Lively.Common.Factories;
using Lively.Common.Helpers.Storage;
using Lively.Models;
using Lively.Models.Enums;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class WallpaperMetadataContractTests
{
    private static string Fixture(string name) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "Wallpaper", name);

    private static void InTemporaryDirectory(Action<string> action)
    {
        var directory = Directory.CreateTempSubdirectory("lively-wallpaper-contract-");
        try { action(directory.FullName); }
        finally { directory.Delete(recursive: true); }
    }

    [TestMethod]
    [DataRow(0, WallpaperType.app, false, false, false, true, true)]
    [DataRow(1, WallpaperType.web, false, true, false, false, true)]
    [DataRow(2, WallpaperType.webaudio, false, true, false, false, true)]
    [DataRow(3, WallpaperType.url, true, true, false, false, false)]
    [DataRow(4, WallpaperType.bizhawk, false, false, false, true, true)]
    [DataRow(5, WallpaperType.unity, false, false, false, true, true)]
    [DataRow(6, WallpaperType.godot, false, false, false, true, true)]
    [DataRow(7, WallpaperType.video, false, false, true, false, false)]
    [DataRow(8, WallpaperType.gif, false, false, true, false, false)]
    [DataRow(9, WallpaperType.unityaudio, false, false, false, true, true)]
    [DataRow(10, WallpaperType.videostream, true, false, true, false, false)]
    [DataRow(11, WallpaperType.picture, false, false, true, false, false)]
    public void WallpaperCategoryIdentityAndClassification(int id, WallpaperType type,
        bool online, bool web, bool media, bool application, bool directory)
    {
        Assert.AreEqual(id, (int)type);
        Assert.AreEqual(online, type.IsOnlineWallpaper());
        Assert.AreEqual(web, type.IsWebWallpaper());
        Assert.AreEqual(media, type.IsMediaWallpaper());
        Assert.AreEqual(application, type.IsApplicationWallpaper());
        Assert.AreEqual(directory, type.IsDirectoryProject());
    }

    [TestMethod]
    public void MetadataFixturePreservesHistoricalFields()
    {
        var original = JsonStorage<LivelyInfoModel>.LoadData(Fixture("LivelyInfo.json"));
        Assert.AreEqual("2.0.0.0", original.AppVersion);
        Assert.AreEqual("Synthetic ไทย 日本語", original.Title);
        Assert.AreEqual("Synthetic wallpaper for compatibility tests", original.Desc);
        Assert.AreEqual("Fixture author", original.Author);
        Assert.AreEqual("GPL-3.0", original.License);
        Assert.AreEqual("https://example.invalid/", original.Contact);
        Assert.AreEqual(WallpaperType.web, original.Type);
        Assert.AreEqual("index.html", original.FileName);
        Assert.AreEqual("thumb.png", original.Thumbnail);
        Assert.AreEqual("preview.gif", original.Preview);
        Assert.IsFalse(original.IsAbsolutePath);
        Assert.IsNull(original.Arguments);
        Assert.IsNull(original.Id);
        Assert.AreEqual(7, original.Version);
        CollectionAssert.AreEqual(new[] { "test", "ไทย" }, original.Tags);
        InTemporaryDirectory(directory =>
        {
            var path = Path.Combine(directory, "LivelyInfo.json");
            JsonStorage<LivelyInfoModel>.StoreData(path, original);
            var expected = JObject.Parse(File.ReadAllText(Fixture("LivelyInfo.json")));
            var actual = JObject.Parse(File.ReadAllText(path));
            foreach (var property in expected.Properties())
                Assert.IsTrue(JToken.DeepEquals(property.Value, actual[property.Name]), property.Name);
            Assert.IsTrue(JToken.DeepEquals(JObject.FromObject(original),
                JObject.FromObject(JsonStorage<LivelyInfoModel>.LoadData(path))));
        });
    }

    [TestMethod]
    public void MinimalMetadataUsesPortableWebDefaults()
    {
        InTemporaryDirectory(directory =>
        {
            var path = Path.Combine(directory, "LivelyInfo.json");
            File.WriteAllText(path, """{"Title":"Minimal","FileName":"index.html"}""");
            var info = new WallpaperLibraryFactory().GetMetadata(directory);
            Assert.AreEqual("Minimal", info.Title);
            Assert.AreEqual("index.html", info.FileName);
            Assert.AreEqual(WallpaperType.web, info.Type);
            Assert.IsFalse(info.IsAbsolutePath);
            Assert.AreEqual(0, info.Version);
            Assert.IsNull(info.Thumbnail);
            Assert.IsNull(info.Preview);
        });
    }

    [TestMethod]
    public void PortableWallpaperResolvesLocalFilesAndPrefersPreview()
    {
        InTemporaryDirectory(directory =>
        {
            File.Copy(Fixture("LivelyInfo.json"), Path.Combine(directory, "LivelyInfo.json"));
            foreach (var name in new[] { "index.html", "thumb.png", "preview.gif", "LivelyProperties.json" })
                File.WriteAllText(Path.Combine(directory, name), "synthetic");
            var library = new WallpaperLibraryFactory().CreateFromDirectory(directory);
            Assert.AreEqual(Path.Combine(directory, "index.html"), library.FilePath);
            Assert.AreEqual(Path.Combine(directory, "LivelyProperties.json"), library.LivelyPropertyPath);
            Assert.AreEqual(Path.Combine(directory, "thumb.png"), library.ThumbnailPath);
            Assert.AreEqual(Path.Combine(directory, "preview.gif"), library.ImagePath);
            Assert.AreEqual("Synthetic ไทย 日本語", library.Title);
            Assert.IsFalse(library.IsSubscribed);
            File.Delete(Path.Combine(directory, "preview.gif"));
            library = new WallpaperLibraryFactory().CreateFromDirectory(directory);
            Assert.IsNull(library.PreviewClipPath);
            Assert.AreEqual(Path.Combine(directory, "thumb.png"), library.ImagePath);
        });
    }

    [TestMethod]
    public void ExplicitExternalWallpaperRetainsFileAndLegacyThumbnailLocation()
    {
        InTemporaryDirectory(directory =>
        {
            var external = Directory.CreateDirectory(Path.Combine(directory, "external")).FullName;
            var libraryFolder = Directory.CreateDirectory(Path.Combine(directory, "library")).FullName;
            var entry = Path.Combine(external, "index.html");
            var property = Path.Combine(external, "LivelyProperties.json");
            var thumb = Path.Combine(libraryFolder, "thumb.png");
            File.WriteAllText(entry, "synthetic");
            File.WriteAllText(property, "{}");
            File.WriteAllText(thumb, "synthetic");
            var metadata = new LivelyInfoModel
            {
                Type = WallpaperType.web, FileName = entry, IsAbsolutePath = true,
                Thumbnail = Path.Combine(external, "thumb.png"), Preview = null
            };
            JsonStorage<LivelyInfoModel>.StoreData(Path.Combine(libraryFolder, "LivelyInfo.json"), metadata);
            var library = new WallpaperLibraryFactory().CreateFromDirectory(libraryFolder);
            Assert.AreEqual(entry, library.FilePath);
            Assert.AreEqual(property, library.LivelyPropertyPath);
            Assert.AreEqual(thumb, library.ThumbnailPath);
            Assert.AreEqual(thumb, library.ImagePath);
        });
    }

    [TestMethod]
    public void OnlineWallpaperReferenceIsNotCombinedWithLocalDirectory()
    {
        InTemporaryDirectory(directory =>
        {
            const string url = "https://example.invalid/wallpaper";
            var metadata = new LivelyInfoModel { Type = WallpaperType.url, FileName = url, IsAbsolutePath = false };
            JsonStorage<LivelyInfoModel>.StoreData(Path.Combine(directory, "LivelyInfo.json"), metadata);
            var library = new WallpaperLibraryFactory().CreateFromDirectory(directory);
            Assert.AreEqual(url, library.FilePath);
            Assert.IsNull(library.LivelyPropertyPath);
        });
    }

    [TestMethod]
    public void MissingMetadataIsRejected()
    {
        InTemporaryDirectory(directory =>
        {
            Assert.ThrowsExactly<FileNotFoundException>(() => new WallpaperLibraryFactory().GetMetadata(directory));
            Assert.IsFalse(File.Exists(Path.Combine(directory, "LivelyInfo.json")));
        });
    }

    [TestMethod]
    public void LegacyLayoutRetainsMonitorAliasOrderAndGeometry()
    {
        var layout = JsonStorage<List<WallpaperLayoutModel>>.LoadData(Fixture("layout.json"));
        Assert.AreEqual(2, layout.Count);
        Assert.AreEqual("synthetic-left", layout[0].Display.DeviceId);
        Assert.AreEqual("synthetic-main", layout[1].Display.DeviceId);
        Assert.AreEqual(new Rectangle(-1920, 0, 1920, 1080), layout[0].Display.Bounds);
        Assert.AreEqual(new Rectangle(0, 0, 2560, 1400), layout[1].Display.WorkingArea);
        Assert.IsTrue(layout[1].Display.IsPrimary);
        Assert.AreEqual(@"C:\SyntheticLivelyFixture\Library\left", layout[0].LivelyInfoPath);
        InTemporaryDirectory(directory =>
        {
            var path = Path.Combine(directory, "layout.json");
            JsonStorage<List<WallpaperLayoutModel>>.StoreData(path, layout);
            var json = JArray.Parse(File.ReadAllText(path));
            Assert.IsNotNull(json[0]!["LivelyScreen"]);
            Assert.IsNull(json[0]!["Display"]);
            Assert.AreEqual("-1920, 0, 1920, 1080", json[0]!["LivelyScreen"]!["Bounds"]!.Value<string>());
            var restored = JsonStorage<List<WallpaperLayoutModel>>.LoadData(path);
            Assert.IsTrue(JToken.DeepEquals(JArray.FromObject(layout), JArray.FromObject(restored)));
        });
    }

    [TestMethod]
    public void ScreensaverLayoutPreservesArrangementAndWallpaperReferences()
    {
        var layout = JsonStorage<ScreenSaverLayoutModel>.LoadData(Fixture("screensaver.json"));
        Assert.AreEqual(WallpaperArrangement.duplicate, layout.Layout);
        Assert.AreEqual(2, layout.Wallpapers.Count);
        Assert.AreEqual("synthetic-left", layout.Wallpapers[0].Display.DeviceId);
        Assert.AreEqual(@"C:\SyntheticLivelyFixture\Library\main", layout.Wallpapers[1].LivelyInfoPath);
        InTemporaryDirectory(directory =>
        {
            var path = Path.Combine(directory, "screensaver.json");
            JsonStorage<ScreenSaverLayoutModel>.StoreData(path, layout);
            Assert.AreEqual(2, JObject.Parse(File.ReadAllText(path))["Layout"]!.Value<int>());
            Assert.IsTrue(JToken.DeepEquals(JObject.FromObject(layout),
                JObject.FromObject(JsonStorage<ScreenSaverLayoutModel>.LoadData(path))));
        });
    }
}
