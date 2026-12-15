using Lively.Common.Helpers.Storage;
using Lively.Models;
using Lively.Models.Enums;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class ScreensaverStorageRecoveryTests
{
    private static void InTemp(Action<string> action)
    {
        var directory = Directory.CreateTempSubdirectory("lively-screensaver-storage-");
        try { action(Path.Combine(directory.FullName, "ScreenSaverLayout.json")); }
        finally { directory.Delete(recursive: true); }
    }

    private static List<ScreenSaverLayoutModel> Layout(string path) =>
        [new ScreenSaverLayoutModel
        {
            Layout = WallpaperArrangement.per,
            Wallpapers = [new(new DisplayMonitor { DeviceId = "synthetic-monitor", Index = 3 }, path)]
        }];

    private static string Wallpaper(List<ScreenSaverLayoutModel> value) =>
        value.Single().Wallpapers.Single().LivelyInfoPath;

    [TestMethod]
    public void ReadOnlyMissingLayoutDoesNotCreateFilesOrAdmitSave()
    {
        InTemp(path =>
        {
            var reader = new ProtectedJsonStorage<List<ScreenSaverLayoutModel>>(path);
            Assert.AreEqual(0, reader.ReadForUse(() => [], out var diagnostic).Count);
            Assert.IsNull(diagnostic);
            Assert.ThrowsExactly<InvalidOperationException>(() => reader.Save(Layout("unexpected")));
            Assert.AreEqual(0, Directory.GetFileSystemEntries(Path.GetDirectoryName(path)!).Length);
        });
    }

    [TestMethod]
    public void ReadOnlyConsumerPrefersPrimaryAndPreservesLegacyShape()
    {
        InTemp(path =>
        {
            const string primary = @"C:\Synthetic\primary";
            JsonStorage<List<ScreenSaverLayoutModel>>.StoreData(path, Layout(primary));
            File.WriteAllText(path + ".bak", "!");
            var before = File.ReadAllBytes(path);
            var reader = new ProtectedJsonStorage<List<ScreenSaverLayoutModel>>(path);
            var value = reader.ReadForUse(() => [], out var diagnostic);
            Assert.AreEqual(primary, Wallpaper(value));
            Assert.AreEqual("synthetic-monitor", value.Single().Wallpapers.Single().Display.DeviceId);
            StringAssert.Contains(File.ReadAllText(path), "LivelyScreen");
            Assert.IsNull(diagnostic);
            CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
            Assert.AreEqual("!", File.ReadAllText(path + ".bak"));
        });
    }

    [TestMethod]
    [DataRow("!")]
    [DataRow("null")]
    public void ReadOnlyCorruptPrimaryUsesBackupWithoutArchivingOrRepair(string damaged)
    {
        InTemp(path =>
        {
            File.WriteAllText(path, damaged);
            JsonStorage<List<ScreenSaverLayoutModel>>.StoreData(path + ".bak", Layout("backup"));
            var backup = File.ReadAllBytes(path + ".bak");
            var reader = new ProtectedJsonStorage<List<ScreenSaverLayoutModel>>(path);
            Assert.AreEqual("backup", Wallpaper(reader.ReadForUse(() => [], out var diagnostic)));
            StringAssert.Contains(diagnostic, path + ".bak");
            Assert.AreEqual(damaged, File.ReadAllText(path));
            CollectionAssert.AreEqual(backup, File.ReadAllBytes(path + ".bak"));
            Assert.AreEqual(2, Directory.GetFileSystemEntries(Path.GetDirectoryName(path)!).Length);
            Assert.ThrowsExactly<InvalidOperationException>(() => reader.Save(Layout("unexpected")));
        });
    }

    [TestMethod]
    public void ReadOnlyMissingPrimaryUsesBackupWithoutRestoringFile()
    {
        InTemp(path =>
        {
            JsonStorage<List<ScreenSaverLayoutModel>>.StoreData(path + ".bak", Layout("backup"));
            var reader = new ProtectedJsonStorage<List<ScreenSaverLayoutModel>>(path);
            Assert.AreEqual("backup", Wallpaper(reader.ReadForUse(() => [], out var diagnostic)));
            Assert.IsNotNull(diagnostic);
            Assert.IsFalse(File.Exists(path));
            Assert.AreEqual(1, Directory.GetFileSystemEntries(Path.GetDirectoryName(path)!).Length);
        });
    }

    [TestMethod]
    public void ReadOnlyLockedPrimaryDoesNotFallBackToBackup()
    {
        InTemp(path =>
        {
            JsonStorage<List<ScreenSaverLayoutModel>>.StoreData(path, Layout("primary"));
            JsonStorage<List<ScreenSaverLayoutModel>>.StoreData(path + ".bak", Layout("backup"));
            var reader = new ProtectedJsonStorage<List<ScreenSaverLayoutModel>>(path);
            using (var held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Assert.ThrowsExactly<IOException>(() => reader.ReadForUse(() => [], out _));
            Assert.AreEqual("primary", Wallpaper(JsonStorage<List<ScreenSaverLayoutModel>>.LoadData(path)));
        });
    }

    [TestMethod]
    public void ReadOnlyInvalidBackupDoesNotSupplyEmptyDefault()
    {
        InTemp(path =>
        {
            File.WriteAllText(path + ".bak", "!");
            var reader = new ProtectedJsonStorage<List<ScreenSaverLayoutModel>>(path);
            Assert.ThrowsExactly<JsonReaderException>(() => reader.ReadForUse(() => [], out _));
            Assert.IsFalse(File.Exists(path));
            Assert.AreEqual("!", File.ReadAllText(path + ".bak"));
        });
    }

    [TestMethod]
    public void EditorRecoversAndArchivesThenReaderObservesNewSave()
    {
        InTemp(path =>
        {
            File.WriteAllText(path, "!");
            JsonStorage<List<ScreenSaverLayoutModel>>.StoreData(path + ".bak", Layout("backup"));
            var editor = new ProtectedJsonStorage<List<ScreenSaverLayoutModel>>(path);
            Assert.AreEqual("backup", Wallpaper(editor.LoadOrCreate(() => [])));
            var archive = Directory.GetFiles(Path.GetDirectoryName(path)!, "*.corrupt-*").Single();
            Assert.AreEqual("!", File.ReadAllText(archive));
            editor.Save(Layout("edited"));
            var reader = new ProtectedJsonStorage<List<ScreenSaverLayoutModel>>(path);
            Assert.AreEqual("edited", Wallpaper(reader.ReadForUse(() => [], out var diagnostic)));
            Assert.IsNull(diagnostic);
            Assert.AreEqual("!", File.ReadAllText(archive));
        });
    }

    [TestMethod]
    public void StaleEditorCannotOverwriteAnotherEditorsSave()
    {
        InTemp(path =>
        {
            var first = new ProtectedJsonStorage<List<ScreenSaverLayoutModel>>(path);
            var stale = new ProtectedJsonStorage<List<ScreenSaverLayoutModel>>(path);
            first.LoadOrCreate(() => Layout("initial"));
            stale.LoadOrCreate(() => []);
            first.Save(Layout("winner"));
            Assert.ThrowsExactly<InvalidDataException>(() => stale.Save(Layout("loser")));
            Assert.ThrowsExactly<InvalidOperationException>(() => stale.Save(Layout("loser")));
            Assert.AreEqual("winner", Wallpaper(JsonStorage<List<ScreenSaverLayoutModel>>.LoadData(path)));
            Assert.AreEqual("initial", Wallpaper(JsonStorage<List<ScreenSaverLayoutModel>>.LoadData(path + ".bak")));
        });
    }
}
