using System.Text;
using Lively.Common.Helpers;
using Lively.Common.Helpers.Storage;
using Lively.Models.LivelyControls;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class AtomicPropertyStorageTests
{
    private static void InTemp(Action<string> action)
    {
        var directory = Directory.CreateTempSubdirectory("lively-property-atomic-");
        try { action(directory.FullName); }
        finally { directory.Delete(recursive: true); }
    }

    private static string Fixture => Path.Combine(AppContext.BaseDirectory, "Fixtures", "all-controls.json");

    private static void AssertOnlyTarget(string path)
    {
        CollectionAssert.AreEqual(new[] { path }, Directory.GetFileSystemEntries(Path.GetDirectoryName(path)!));
    }

    [TestMethod]
    public void TokenWriterPreservesPriorTextBytesAndPublishesCompleteReplacement()
    {
        InTemp(directory =>
        {
            var path = Path.Combine(directory, "properties.json");
            File.WriteAllText(path, new string('x', 10000));
            var json = JObject.Parse("""{"slider":{"value":0},"items":[1,"ไทย",null],"optional":null}""");
            JsonUtil.Write(path, json);
            CollectionAssert.AreEqual(new UTF8Encoding(false).GetBytes(json.ToString()), File.ReadAllBytes(path));
            Assert.IsTrue(JToken.DeepEquals(json, JsonUtil.ReadJObject(path)));
            AssertOnlyTarget(path);
        });
    }

    [TestMethod]
    public void TokenWriterLockedDestinationPreservesExistingBytes()
    {
        InTemp(directory =>
        {
            var path = Path.Combine(directory, "properties.json");
            File.WriteAllText(path, """{"original":true}""");
            var before = File.ReadAllBytes(path);
            using (var held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Assert.ThrowsExactly<IOException>(() => JsonUtil.Write(path, new JObject { ["next"] = true }));
            CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
            AssertOnlyTarget(path);
        });
    }

    [TestMethod]
    public void TokenWriterRejectsRedirectedDestination()
    {
        InTemp(directory =>
        {
            var target = Path.Combine(directory, "external.json");
            var path = Path.Combine(directory, "properties.json");
            File.WriteAllText(target, """{"original":true}""");
            File.CreateSymbolicLink(path, target);
            try
            {
                Assert.ThrowsExactly<InvalidDataException>(() => JsonUtil.Write(path, new JObject()));
                Assert.AreEqual("""{"original":true}""", File.ReadAllText(target));
                Assert.AreEqual(2, Directory.GetFileSystemEntries(directory).Length);
            }
            finally { File.Delete(path); }
        });
    }

    [TestMethod]
    public void ControlSaveRetainsLegacyPolymorphicSerializationAndValues()
    {
        InTemp(directory =>
        {
            var path = Path.Combine(directory, "LivelyProperties.json");
            var controls = LivelyPropertyUtil.GetControls(Fixture);
            ((SliderModel)controls["slider"]).Value = 3;
            ((TextboxModel)controls["textbox"]).Value = "ไทย 日本語";
            var expected = JsonConvert.SerializeObject(controls, Formatting.Indented);
            File.WriteAllText(path, new string('x', 10000));
            LivelyPropertyUtil.SaveControls(path, controls);
            CollectionAssert.AreEqual(new UTF8Encoding(false).GetBytes(expected), File.ReadAllBytes(path));
            var restored = LivelyPropertyUtil.GetControls(path);
            CollectionAssert.AreEqual(controls.Keys.ToArray(), restored.Keys.ToArray());
            foreach (var key in controls.Keys)
                Assert.AreEqual(controls[key].GetType(), restored[key].GetType());
            Assert.AreEqual(3d, ((SliderModel)restored["slider"]).Value);
            Assert.AreEqual("ไทย 日本語", ((TextboxModel)restored["textbox"]).Value);
            AssertOnlyTarget(path);
        });
    }

    [TestMethod]
    public void ControlSaveLockedDestinationPreservesExistingCustomization()
    {
        InTemp(directory =>
        {
            var path = Path.Combine(directory, "LivelyProperties.json");
            File.Copy(Fixture, path);
            var before = File.ReadAllBytes(path);
            var controls = LivelyPropertyUtil.GetControls(path);
            ((TextboxModel)controls["textbox"]).Value = "changed";
            using (var held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Assert.ThrowsExactly<IOException>(() => LivelyPropertyUtil.SaveControls(path, controls));
            CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
            AssertOnlyTarget(path);
        });
    }

    [TestMethod]
    public void ControlSaveRejectsRedirectedParent()
    {
        InTemp(directory =>
        {
            var outside = Directory.CreateDirectory(Path.Combine(directory, "outside")).FullName;
            var link = Path.Combine(directory, "link");
            Directory.CreateSymbolicLink(link, outside);
            try
            {
                Assert.ThrowsExactly<InvalidDataException>(() =>
                    LivelyPropertyUtil.SaveControls(Path.Combine(link, "LivelyProperties.json"),
                        LivelyPropertyUtil.GetControls(Fixture)));
                Assert.AreEqual(0, Directory.GetFileSystemEntries(outside).Length);
            }
            finally { Directory.Delete(link); }
        });
    }
}
