using Lively.Common.Helpers.Storage;
using Lively.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class ProtectedJsonStorageTests
{
    private static void InTemp(Action<string> action)
    {
        var directory = Directory.CreateTempSubdirectory("lively-protected-json-");
        try { action(directory.FullName); }
        finally { directory.Delete(recursive: true); }
    }

    private sealed class Sample
    {
        public string? Name { get; set; }
    }

    [TestMethod]
    public void MissingDocumentCreatesDefaultAndAllowsSubsequentSave()
    {
        InTemp(directory =>
        {
            var path = Path.Combine(directory, "sample.json");
            var storage = new ProtectedJsonStorage<Sample>(path);
            Assert.ThrowsExactly<InvalidOperationException>(() => storage.Save(new Sample()));
            var value = storage.LoadOrCreate(() => new Sample { Name = "initial" });
            Assert.AreEqual("initial", value.Name);
            value.Name = "updated";
            storage.Save(value);
            Assert.AreEqual("updated", JsonStorage<Sample>.LoadData(path).Name);
        });
    }

    [TestMethod]
    public void ValidDocumentDoesNotInvokeDefaultFactory()
    {
        InTemp(directory =>
        {
            var path = Path.Combine(directory, "sample.json");
            File.WriteAllText(path, """{"Name":"existing"}""");
            var before = File.ReadAllBytes(path);
            var storage = new ProtectedJsonStorage<Sample>(path);
            Assert.AreEqual("existing", storage.LoadOrCreate(() => throw new AssertFailedException()).Name);
            CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
        });
    }

    [TestMethod]
    [DataRow("!")]
    [DataRow("null")]
    public void InvalidDocumentNeverInvokesDefaultsOrAllowsSave(string invalid)
    {
        InTemp(directory =>
        {
            var path = Path.Combine(directory, "sample.json");
            File.WriteAllText(path, invalid);
            var before = File.ReadAllBytes(path);
            var storage = new ProtectedJsonStorage<Sample>(path);
            int defaults = 0;
            Assert.ThrowsExactly<InvalidDataException>(() => storage.LoadOrCreate(() => { defaults++; return new Sample(); }));
            Assert.AreEqual(0, defaults);
            Assert.ThrowsExactly<InvalidOperationException>(() => storage.Save(new Sample()));
            CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
        });
    }

    [TestMethod]
    public void FailedReloadRevokesSaveUntilSuccessfulLoad()
    {
        InTemp(directory =>
        {
            var path = Path.Combine(directory, "sample.json");
            var storage = new ProtectedJsonStorage<Sample>(path);
            storage.LoadOrCreate(() => new Sample { Name = "initial" });
            File.WriteAllText(path, "!");
            Assert.ThrowsExactly<InvalidDataException>(() => storage.LoadOrCreate(() => new Sample()));
            Assert.ThrowsExactly<InvalidOperationException>(() => storage.Save(new Sample()));
            Assert.AreEqual("!", File.ReadAllText(path));
            File.WriteAllText(path, """{"Name":"repaired"}""");
            Assert.AreEqual("repaired", storage.LoadOrCreate(() => new Sample()).Name);
            storage.Save(new Sample { Name = "saved" });
            Assert.AreEqual("saved", JsonStorage<Sample>.LoadData(path).Name);
        });
    }

    [TestMethod]
    public void LockedDocumentIsNotTreatedAsMissing()
    {
        InTemp(directory =>
        {
            var path = Path.Combine(directory, "sample.json");
            File.WriteAllText(path, """{"Name":"existing"}""");
            var storage = new ProtectedJsonStorage<Sample>(path);
            int defaults = 0;
            using (var held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Assert.ThrowsExactly<InvalidDataException>(() => storage.LoadOrCreate(() => { defaults++; return new Sample(); }));
            Assert.AreEqual(0, defaults);
            Assert.ThrowsExactly<InvalidOperationException>(() => storage.Save(new Sample()));
            Assert.AreEqual("""{"Name":"existing"}""", File.ReadAllText(path));
        });
    }

    [TestMethod]
    public void CompetingFirstCreationIsNeverOverwritten()
    {
        InTemp(directory =>
        {
            var path = Path.Combine(directory, "sample.json");
            var storage = new ProtectedJsonStorage<Sample>(path);
            Assert.ThrowsExactly<InvalidDataException>(() => storage.LoadOrCreate(() =>
            {
                File.WriteAllText(path, """{"Name":"winner"}""");
                return new Sample { Name = "loser" };
            }));
            Assert.AreEqual("winner", JsonStorage<Sample>.LoadData(path).Name);
            Assert.ThrowsExactly<InvalidOperationException>(() => storage.Save(new Sample()));
            CollectionAssert.AreEqual(new[] { path }, Directory.GetFileSystemEntries(directory));
        });
    }

    [TestMethod]
    public void RedirectedDocumentIsRejectedWithoutReadingOrReplacingIt()
    {
        InTemp(directory =>
        {
            var external = Path.Combine(directory, "external.json");
            var path = Path.Combine(directory, "sample.json");
            File.WriteAllText(external, """{"Name":"external"}""");
            File.CreateSymbolicLink(path, external);
            try
            {
                var storage = new ProtectedJsonStorage<Sample>(path);
                Assert.ThrowsExactly<InvalidDataException>(() => storage.LoadOrCreate(() => new Sample()));
                Assert.ThrowsExactly<InvalidOperationException>(() => storage.Save(new Sample()));
                Assert.AreEqual("""{"Name":"external"}""", File.ReadAllText(external));
            }
            finally { File.Delete(path); }
        });
    }

    [TestMethod]
    public void InvalidSettingsAndRulesAreNotReplacedByDefaults()
    {
        InTemp(directory =>
        {
            var settings = Path.Combine(directory, "Settings.json");
            var rules = Path.Combine(directory, "AppRules.json");
            File.WriteAllText(settings, "null");
            File.WriteAllText(rules, "!");
            Assert.ThrowsExactly<InvalidDataException>(() =>
                new ProtectedJsonStorage<SettingsModel>(settings).LoadOrCreate(() => new SettingsModel()));
            Assert.ThrowsExactly<InvalidDataException>(() =>
                new ProtectedJsonStorage<List<ApplicationRulesModel>>(rules).LoadOrCreate(() => new List<ApplicationRulesModel>()));
            Assert.AreEqual("null", File.ReadAllText(settings));
            Assert.AreEqual("!", File.ReadAllText(rules));
        });
    }
}
