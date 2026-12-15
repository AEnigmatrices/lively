using System.Text;
using Lively.Common.Helpers.Storage;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class ProtectedJsonBackupTests
{
    private static void InTemp(Action<string> action)
    {
        var directory = Directory.CreateTempSubdirectory("lively-json-backup-");
        try { action(Path.Combine(directory.FullName, "sample.json")); }
        finally { directory.Delete(recursive: true); }
    }

    private sealed class Sample
    {
        public string? Name { get; set; }
        [JsonIgnore]
        public bool FailSerialization { get; set; }
        public string Extra => FailSerialization ? throw new InvalidOperationException("Synthetic failure.") : "ok";
    }

    [TestMethod]
    public void FirstSaveBacksUpExactLegacyBytesAndSecondSaveRotatesBackup()
    {
        InTemp(path =>
        {
            File.WriteAllText(path, """{"Name":"legacy","unknown":"ไทย"}""", Encoding.Unicode);
            var first = File.ReadAllBytes(path);
            var storage = new ProtectedJsonStorage<Sample>(path);
            storage.LoadOrCreate(() => new Sample());
            storage.Save(new Sample { Name = "second" });
            CollectionAssert.AreEqual(first, File.ReadAllBytes(path + ".bak"));
            var second = File.ReadAllBytes(path);
            storage.Save(new Sample { Name = "third" });
            CollectionAssert.AreEqual(second, File.ReadAllBytes(path + ".bak"));
            Assert.AreEqual("third", JsonStorage<Sample>.LoadData(path).Name);
            Assert.AreEqual(2, Directory.GetFileSystemEntries(Path.GetDirectoryName(path)!).Length);
        });
    }

    [TestMethod]
    public void MissingPrimaryRecoversExactValidatedBackupWithoutInvokingDefaults()
    {
        InTemp(path =>
        {
            File.WriteAllText(path + ".bak", """{"Name":"backup","unknown":"ไทย"}""", Encoding.Unicode);
            var original = File.ReadAllBytes(path + ".bak");
            var storage = new ProtectedJsonStorage<Sample>(path);
            Assert.AreEqual("backup", storage.LoadOrCreate(() => throw new AssertFailedException()).Name);
            CollectionAssert.AreEqual(original, File.ReadAllBytes(path));
            CollectionAssert.AreEqual(original, File.ReadAllBytes(path + ".bak"));
            storage.Save(new Sample { Name = "updated" });
            Assert.AreEqual("updated", JsonStorage<Sample>.LoadData(path).Name);
        });
    }

    [TestMethod]
    [DataRow("!")]
    [DataRow("null")]
    public void InvalidBackupDoesNotCreateDefaultOrPrimary(string invalid)
    {
        InTemp(path =>
        {
            File.WriteAllText(path + ".bak", invalid);
            var storage = new ProtectedJsonStorage<Sample>(path);
            int defaults = 0;
            Assert.ThrowsExactly<InvalidDataException>(() => storage.LoadOrCreate(() => { defaults++; return new Sample(); }));
            Assert.AreEqual(0, defaults);
            Assert.IsFalse(File.Exists(path));
            Assert.AreEqual(invalid, File.ReadAllText(path + ".bak"));
            Assert.ThrowsExactly<InvalidOperationException>(() => storage.Save(new Sample()));
        });
    }

    [TestMethod]
    [DataRow("!")]
    [DataRow("null")]
    public void ExistingCorruptPrimaryIsArchivedBeforeRestoringExactBackup(string damaged)
    {
        InTemp(path =>
        {
            File.WriteAllText(path, damaged, Encoding.Unicode);
            File.WriteAllText(path + ".bak", """{"Name":"backup","unknown":"ไทย"}""", Encoding.Unicode);
            var original = File.ReadAllBytes(path);
            var backup = File.ReadAllBytes(path + ".bak");
            var storage = new ProtectedJsonStorage<Sample>(path);
            Assert.AreEqual("backup", storage.LoadOrCreate(() => throw new AssertFailedException()).Name);
            var archive = Archives(path).Single();
            CollectionAssert.AreEqual(original, File.ReadAllBytes(archive));
            CollectionAssert.AreEqual(backup, File.ReadAllBytes(path));
            CollectionAssert.AreEqual(backup, File.ReadAllBytes(path + ".bak"));
            StringAssert.Contains(storage.LastRecoveryMessage, archive);
            storage.Save(new Sample { Name = "updated" });
            CollectionAssert.AreEqual(original, File.ReadAllBytes(archive));
            CollectionAssert.AreEqual(backup, File.ReadAllBytes(path + ".bak"));
            Assert.AreEqual("updated", JsonStorage<Sample>.LoadData(path).Name);
        });
    }

    private static string[] Archives(string path) =>
        Directory.GetFiles(Path.GetDirectoryName(path)!, Path.GetFileName(path) + ".corrupt-*");

    [TestMethod]
    [DataRow("!")]
    [DataRow("null")]
    public void InvalidBackupPreventsCorruptPrimaryRecovery(string invalid)
    {
        InTemp(path =>
        {
            File.WriteAllText(path, "!");
            File.WriteAllText(path + ".bak", invalid);
            var storage = new ProtectedJsonStorage<Sample>(path);
            Assert.ThrowsExactly<InvalidDataException>(() => storage.LoadOrCreate(() => new Sample()));
            Assert.ThrowsExactly<InvalidOperationException>(() => storage.Save(new Sample()));
            Assert.AreEqual("!", File.ReadAllText(path));
            Assert.AreEqual(invalid, File.ReadAllText(path + ".bak"));
            Assert.AreEqual(0, Archives(path).Length);
            Assert.IsNull(storage.LastRecoveryMessage);
        });
    }

    [TestMethod]
    public void LockedPrimaryIsNotClassifiedAsCorruption()
    {
        InTemp(path =>
        {
            File.WriteAllText(path, """{"Name":"primary"}""");
            File.WriteAllText(path + ".bak", """{"Name":"backup"}""");
            var storage = new ProtectedJsonStorage<Sample>(path);
            using (var held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Assert.ThrowsExactly<InvalidDataException>(() => storage.LoadOrCreate(() => new Sample()));
            Assert.AreEqual("""{"Name":"primary"}""", File.ReadAllText(path));
            Assert.AreEqual("""{"Name":"backup"}""", File.ReadAllText(path + ".bak"));
            Assert.AreEqual(0, Archives(path).Length);
        });
    }

    [TestMethod]
    public void LockedBackupPreventsCorruptPrimaryRecovery()
    {
        InTemp(path =>
        {
            File.WriteAllText(path, "!");
            File.WriteAllText(path + ".bak", """{"Name":"backup"}""");
            var storage = new ProtectedJsonStorage<Sample>(path);
            using (var held = new FileStream(path + ".bak", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Assert.ThrowsExactly<InvalidDataException>(() => storage.LoadOrCreate(() => new Sample()));
            Assert.AreEqual("!", File.ReadAllText(path));
            Assert.AreEqual("""{"Name":"backup"}""", File.ReadAllText(path + ".bak"));
            Assert.AreEqual(0, Archives(path).Length);
        });
    }

    [TestMethod]
    public void ReadOnlyDamagedPrimaryRetainsArchiveAndBlocksSave()
    {
        InTemp(path =>
        {
            File.WriteAllText(path, "!");
            File.WriteAllText(path + ".bak", """{"Name":"backup"}""");
            File.SetAttributes(path, FileAttributes.ReadOnly);
            try
            {
                var storage = new ProtectedJsonStorage<Sample>(path);
                Assert.ThrowsExactly<InvalidDataException>(() => storage.LoadOrCreate(() => new Sample()));
                Assert.ThrowsExactly<InvalidOperationException>(() => storage.Save(new Sample()));
                Assert.AreEqual("!", File.ReadAllText(path));
                Assert.AreEqual("!", File.ReadAllText(Archives(path).Single()));
                Assert.AreEqual("""{"Name":"backup"}""", File.ReadAllText(path + ".bak"));
            }
            finally { File.SetAttributes(path, FileAttributes.Normal); }
        });
    }

    [TestMethod]
    public void RepeatedRecoveryNeverOverwritesEarlierDamageArchive()
    {
        InTemp(path =>
        {
            File.WriteAllText(path, "!");
            File.WriteAllText(path + ".bak", """{"Name":"backup"}""");
            var storage = new ProtectedJsonStorage<Sample>(path);
            storage.LoadOrCreate(() => new Sample());
            var first = Archives(path).Single();
            File.WriteAllText(path, "null");
            storage.LoadOrCreate(() => new Sample());
            Assert.AreEqual(2, Archives(path).Length);
            Assert.AreEqual("!", File.ReadAllText(first));
            Assert.AreEqual("null", File.ReadAllText(Archives(path).Single(x => x != first)));
            storage.LoadOrCreate(() => new Sample());
            Assert.IsNull(storage.LastRecoveryMessage);
            Assert.AreEqual(2, Archives(path).Length);
        });
    }

    [TestMethod]
    public void RedirectedBackupCannotBeUsedToRecoverDamagedPrimary()
    {
        InTemp(path =>
        {
            File.WriteAllText(path, "!");
            var external = Path.Combine(Path.GetDirectoryName(path)!, "external.json");
            File.WriteAllText(external, """{"Name":"external"}""");
            File.CreateSymbolicLink(path + ".bak", external);
            try
            {
                var storage = new ProtectedJsonStorage<Sample>(path);
                Assert.ThrowsExactly<InvalidDataException>(() => storage.LoadOrCreate(() => new Sample()));
                Assert.AreEqual("!", File.ReadAllText(path));
                Assert.AreEqual("""{"Name":"external"}""", File.ReadAllText(external));
                Assert.AreEqual(0, Archives(path).Length);
            }
            finally { File.Delete(path + ".bak"); }
        });
    }

    [TestMethod]
    public void ChangedPrimaryBlocksSaveWithoutRotatingBackup()
    {
        InTemp(path =>
        {
            var storage = new ProtectedJsonStorage<Sample>(path);
            storage.LoadOrCreate(() => new Sample { Name = "first" });
            storage.Save(new Sample { Name = "second" });
            var backup = File.ReadAllBytes(path + ".bak");
            File.WriteAllText(path, """{"Name":"external"}""");
            Assert.ThrowsExactly<InvalidDataException>(() => storage.Save(new Sample { Name = "third" }));
            Assert.ThrowsExactly<InvalidOperationException>(() => storage.Save(new Sample()));
            Assert.AreEqual("external", JsonStorage<Sample>.LoadData(path).Name);
            CollectionAssert.AreEqual(backup, File.ReadAllBytes(path + ".bak"));
        });
    }

    [TestMethod]
    public void LockedBackupPreventsPrimaryPublication()
    {
        InTemp(path =>
        {
            var storage = new ProtectedJsonStorage<Sample>(path);
            storage.LoadOrCreate(() => new Sample { Name = "first" });
            storage.Save(new Sample { Name = "second" });
            var primary = File.ReadAllBytes(path);
            var backup = File.ReadAllBytes(path + ".bak");
            using (var held = new FileStream(path + ".bak", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Assert.ThrowsExactly<IOException>(() => storage.Save(new Sample { Name = "third" }));
            CollectionAssert.AreEqual(primary, File.ReadAllBytes(path));
            CollectionAssert.AreEqual(backup, File.ReadAllBytes(path + ".bak"));
        });
    }

    [TestMethod]
    public void SerializationFailureChangesNeitherPrimaryNorBackup()
    {
        InTemp(path =>
        {
            var storage = new ProtectedJsonStorage<Sample>(path);
            storage.LoadOrCreate(() => new Sample { Name = "first" });
            storage.Save(new Sample { Name = "second" });
            var primary = File.ReadAllBytes(path);
            var backup = File.ReadAllBytes(path + ".bak");
            Assert.ThrowsExactly<JsonSerializationException>(() => storage.Save(new Sample { FailSerialization = true }));
            CollectionAssert.AreEqual(primary, File.ReadAllBytes(path));
            CollectionAssert.AreEqual(backup, File.ReadAllBytes(path + ".bak"));
        });
    }

    [TestMethod]
    public void RedirectedBackupCannotBeRestoredOrOverwritten()
    {
        InTemp(path =>
        {
            var external = Path.Combine(Path.GetDirectoryName(path)!, "external.json");
            File.WriteAllText(external, """{"Name":"external"}""");
            File.CreateSymbolicLink(path + ".bak", external);
            try
            {
                var storage = new ProtectedJsonStorage<Sample>(path);
                Assert.ThrowsExactly<InvalidDataException>(() => storage.LoadOrCreate(() => new Sample()));
                Assert.IsFalse(File.Exists(path));
                File.WriteAllText(path, """{"Name":"primary"}""");
                storage.LoadOrCreate(() => new Sample());
                Assert.ThrowsExactly<InvalidDataException>(() => storage.Save(new Sample { Name = "next" }));
                Assert.AreEqual("""{"Name":"primary"}""", File.ReadAllText(path));
                Assert.AreEqual("""{"Name":"external"}""", File.ReadAllText(external));
            }
            finally { File.Delete(path + ".bak"); }
        });
    }

    [TestMethod]
    public void DeletedPrimaryAfterLoadBlocksSaveAndRetainsBackup()
    {
        InTemp(path =>
        {
            var storage = new ProtectedJsonStorage<Sample>(path);
            storage.LoadOrCreate(() => new Sample { Name = "first" });
            storage.Save(new Sample { Name = "second" });
            var backup = File.ReadAllBytes(path + ".bak");
            File.Delete(path);
            Assert.ThrowsExactly<InvalidDataException>(() => storage.Save(new Sample { Name = "third" }));
            Assert.IsFalse(File.Exists(path));
            CollectionAssert.AreEqual(backup, File.ReadAllBytes(path + ".bak"));
        });
    }
}
