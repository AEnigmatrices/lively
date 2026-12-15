using Lively.Common.Helpers.Storage;
using Lively.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class SettingsOwnershipTests
{
    private static void InTemp(Action<string> action)
    {
        var directory = Directory.CreateTempSubdirectory("lively-settings-ownership-");
        try { action(Path.Combine(directory.FullName, "Settings.json")); }
        finally { directory.Delete(recursive: true); }
    }

    [TestMethod]
    public void UpdatePublishesNewModelOnlyAfterPersistence()
    {
        InTemp(path =>
        {
            var owner = new SettingsDocumentStore(path);
            owner.Reload();
            var original = owner.Current;
            var volume = original.AudioVolumeGlobal;
            var (before, after) = owner.Update(candidate =>
            {
                candidate.AudioVolumeGlobal = 12;
                candidate.Language = "th-TH";
                Assert.AreSame(original, owner.Current);
                Assert.AreEqual(volume, JsonStorage<SettingsModel>.LoadData(path).AudioVolumeGlobal);
            });
            Assert.AreSame(original, before);
            Assert.AreSame(after, owner.Current);
            Assert.AreNotSame(before, after);
            Assert.AreEqual(volume, original.AudioVolumeGlobal);
            Assert.AreEqual(12, JsonStorage<SettingsModel>.LoadData(path).AudioVolumeGlobal);
            Assert.AreEqual("th-TH", owner.Current.Language);
        });
    }

    [TestMethod]
    public void FailedMutationDoesNotPublishOrPersistPartialChanges()
    {
        InTemp(path =>
        {
            var owner = new SettingsDocumentStore(path);
            owner.Reload();
            var original = owner.Current;
            var bytes = File.ReadAllBytes(path);
            Assert.ThrowsExactly<InvalidOperationException>(() => owner.Update(candidate =>
            {
                candidate.Language = "changed";
                throw new InvalidOperationException("Synthetic mutation failure.");
            }));
            Assert.AreSame(original, owner.Current);
            CollectionAssert.AreEqual(bytes, File.ReadAllBytes(path));
            Assert.IsFalse(File.Exists(path + ".bak"));
        });
    }

    [TestMethod]
    public void FailedPersistenceRetainsRuntimeModel()
    {
        InTemp(path =>
        {
            var owner = new SettingsDocumentStore(path);
            owner.Reload();
            owner.Update(candidate => candidate.AudioVolumeGlobal = 25);
            var original = owner.Current;
            var bytes = File.ReadAllBytes(path);
            using (var held = new FileStream(path + ".bak", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Assert.ThrowsExactly<IOException>(() => owner.Update(candidate => candidate.AudioVolumeGlobal = 99));
            Assert.AreSame(original, owner.Current);
            Assert.AreEqual(25, owner.Current.AudioVolumeGlobal);
            CollectionAssert.AreEqual(bytes, File.ReadAllBytes(path));
        });
    }

    [TestMethod]
    public void ConcurrentUpdatesStartFromLatestCommittedModel()
    {
        InTemp(path =>
        {
            var owner = new SettingsDocumentStore(path);
            owner.Reload();
            owner.Update(candidate => candidate.AudioVolumeGlobal = 0);
            Parallel.For(0, 12, _ => owner.Update(candidate => candidate.AudioVolumeGlobal++));
            Assert.AreEqual(12, owner.Current.AudioVolumeGlobal);
            Assert.AreEqual(12, JsonStorage<SettingsModel>.LoadData(path).AudioVolumeGlobal);
        });
    }

    [TestMethod]
    public void CopyPreservesUnmappedSettingsAndLiveDisplayIdentity()
    {
        InTemp(path =>
        {
            var owner = new SettingsDocumentStore(path);
            owner.Reload();
            var display = new DisplayMonitor { DeviceId = "synthetic", HMonitor = new IntPtr(42), Index = 3 };
            owner.Update(candidate =>
            {
                candidate.SelectedDisplay = display;
                candidate.SelectedAudioOutputDisplay = display;
                candidate.ProcessMonitorGridTileSize = 87;
            });
            var original = owner.Current;
            owner.Update(candidate => candidate.Language = "th-TH");
            Assert.AreSame(display, owner.Current.SelectedDisplay);
            Assert.AreSame(display, owner.Current.SelectedAudioOutputDisplay);
            Assert.AreEqual(87, owner.Current.ProcessMonitorGridTileSize);
            Assert.AreNotSame(original, owner.Current);
        });
    }

    [TestMethod]
    public void FailedReloadPreservesCurrentButPreventsFutureCommit()
    {
        InTemp(path =>
        {
            JsonStorage<SettingsModel>.StoreData(path, new SettingsModel());
            var owner = new SettingsDocumentStore(path);
            owner.Reload();
            var original = owner.Current;
            File.WriteAllText(path, "!");
            Assert.ThrowsExactly<InvalidDataException>(() => owner.Reload());
            Assert.ThrowsExactly<InvalidOperationException>(() => owner.Update(candidate => candidate.AudioVolumeGlobal = 1));
            Assert.AreSame(original, owner.Current);
            Assert.AreEqual("!", File.ReadAllText(path));
        });
    }
}
