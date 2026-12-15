using System.Text;
using Lively.Common.Helpers.Storage;
using Lively.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class JsonStorageCharacterizationTests
{
    private static void InTemp(Action<string> action)
    {
        var directory = Directory.CreateTempSubdirectory("lively-json-contract-");
        try { action(directory.FullName); }
        finally { directory.Delete(recursive: true); }
    }

    private sealed class Sample
    {
        public string? Name { get; set; }
        public int Number { get; set; } = 17;
        public string? Optional { get; set; }
        public int Field = 5;
    }

    [TestMethod]
    public void WriterUsesUtf8WithoutBomAndIncludesPublicFieldsAndNulls()
    {
        InTemp(directory =>
        {
            var path = Path.Combine(directory, "sample.json");
            JsonStorage<Sample>.StoreData(path, new Sample { Name = "ไทย 日本語" });
            var bytes = File.ReadAllBytes(path);
            Assert.IsFalse(bytes.AsSpan().StartsWith(Encoding.UTF8.GetPreamble()));
            var text = new UTF8Encoding(false, true).GetString(bytes);
            StringAssert.Contains(text, "ไทย 日本語");
            var json = JObject.Parse(text);
            Assert.AreEqual("ไทย 日本語", json["Name"]!.Value<string>());
            Assert.AreEqual(17, json["Number"]!.Value<int>());
            Assert.AreEqual(5, json["Field"]!.Value<int>());
            Assert.AreEqual(JTokenType.Null, json["Optional"]!.Type);
            Assert.IsTrue(text.Contains(Environment.NewLine));
        });
    }

    [TestMethod]
    public void ReaderAcceptsLegacyUtf16BomAndPreservesOriginalBytes()
    {
        InTemp(directory =>
        {
            var path = Path.Combine(directory, "legacy.json");
            File.WriteAllText(path, """{"Name":"ไทย 日本語","Number":0}""", Encoding.Unicode);
            var before = File.ReadAllBytes(path);
            var sample = JsonStorage<Sample>.LoadData(path);
            Assert.AreEqual("ไทย 日本語", sample.Name);
            Assert.AreEqual(0, sample.Number);
            CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
        });
    }

    [TestMethod]
    public void ReaderMatchesCaseInsensitivelyAndUsesDefaultsForAbsentMembers()
    {
        InTemp(directory =>
        {
            var path = Path.Combine(directory, "legacy.json");
            File.WriteAllText(path, """{"name":"legacy","FIELD":9,"Unknown":{"value":1}}""");
            var sample = JsonStorage<Sample>.LoadData(path);
            Assert.AreEqual("legacy", sample.Name);
            Assert.AreEqual(17, sample.Number);
            Assert.AreEqual(9, sample.Field);
            Assert.IsNull(sample.Optional);
        });
    }

    [TestMethod]
    public void TypeMetadataDoesNotChangeRequestedClrType()
    {
        InTemp(directory =>
        {
            var path = Path.Combine(directory, "sample.json");
            // Deliberately unresolvable synthetic type; do not activate metadata.
            File.WriteAllText(path, """{"$type":"Synthetic.Missing, Synthetic.Missing","Name":"safe"}""");
            var sample = JsonStorage<Sample>.LoadData(path);
            Assert.AreEqual(typeof(Sample), sample.GetType());
            Assert.AreEqual("safe", sample.Name);
        });
    }

    [TestMethod]
    public void LayoutWriterRetainsLegacyLivelyScreenPropertyAndPath()
    {
        InTemp(directory =>
        {
            var path = Path.Combine(directory, "layout.json");
            const string external = @"C:\Synthetic Fixture\wallpaper\LivelyInfo.json";
            var layout = new List<WallpaperLayoutModel>
            {
                new(new DisplayMonitor { DeviceId = "synthetic-monitor", Index = 3 }, external)
            };
            JsonStorage<List<WallpaperLayoutModel>>.StoreData(path, layout);
            var json = (JObject)JArray.Parse(File.ReadAllText(path))[0];
            Assert.IsNull(json["Display"]);
            Assert.AreEqual("synthetic-monitor", json["LivelyScreen"]!["DeviceId"]!.Value<string>());
            Assert.AreEqual(3, json["LivelyScreen"]!["Index"]!.Value<int>());
            Assert.AreEqual(external, json["LivelyInfoPath"]!.Value<string>());
            var restored = JsonStorage<List<WallpaperLayoutModel>>.LoadData(path);
            Assert.AreEqual(external, restored.Single().LivelyInfoPath);
            Assert.AreEqual("synthetic-monitor", restored.Single().Display.DeviceId);
        });
    }

    [TestMethod]
    public void MissingParentIsNotSilentlyCreatedByWriter()
    {
        InTemp(directory =>
        {
            var parent = Path.Combine(directory, "missing");
            var path = Path.Combine(parent, "sample.json");
            Assert.ThrowsExactly<DirectoryNotFoundException>(() =>
                JsonStorage<Sample>.StoreData(path, new Sample()));
            Assert.IsFalse(Directory.Exists(parent));
        });
    }

    [TestMethod]
    public void ExclusivelyLockedFileReadFailsWithoutChangingExistingBytes()
    {
        InTemp(directory =>
        {
            var path = Path.Combine(directory, "sample.json");
            File.WriteAllText(path, """{"Name":"preserved"}""");
            var before = File.ReadAllBytes(path);
            using (var held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Assert.ThrowsExactly<IOException>(() => JsonStorage<Sample>.LoadData(path));
            CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
        });
    }

    [TestMethod]
    public void JsonUtilPreservesNestedObjectsArraysAndExplicitNulls()
    {
        InTemp(directory =>
        {
            var path = Path.Combine(directory, "properties.json");
            var original = JObject.Parse("""{"slider":{"value":0},"items":[1,"ไทย",null],"optional":null}""");
            JsonUtil.Write(path, original);
            Assert.IsTrue(JToken.DeepEquals(original, JsonUtil.ReadJObject(path)));
            Assert.IsTrue(JToken.DeepEquals(original, JsonUtil.ReadJToken(path)));
        });
    }
}
