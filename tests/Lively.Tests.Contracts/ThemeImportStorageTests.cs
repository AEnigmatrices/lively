using Lively.Common.Helpers.Archive;
using Lively.Common.Helpers.Storage;
using Lively.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class ThemeImportStorageTests
{
    private static void InTemp(Action<string, string> action)
    {
        var parent = Directory.CreateTempSubdirectory("lively-theme-import-");
        try { action(parent.FullName, Path.Combine(parent.FullName, "Themes")); }
        finally { parent.Delete(true); }
    }

    private static string MakeSource(string parent, string name = "picture.png")
    {
        var path = Path.Combine(parent, name);
        File.WriteAllBytes(path, new byte[] { 1, 2, 3, 4 });
        return path;
    }

    private static void AssertNoStages(string parent)
    {
        var staging = Path.Combine(parent, ".theme-staging");
        Assert.IsTrue(!Directory.Exists(staging) || Directory.GetFileSystemEntries(staging).Length == 0);
    }

    [TestMethod]
    public void CompleteThemePublishesPortableMetadataAndCopiedAsset()
    {
        InTemp((parent, root) =>
        {
            var source = MakeSource(parent);
            var theme = ThemeImportStorage.ImportPicture(root, source, "Synthetic", "Description");
            var folder = Path.GetDirectoryName(theme.File)!;
            Assert.AreEqual(root, Path.GetDirectoryName(folder));
            Assert.AreEqual(theme.File, theme.Preview);
            Assert.IsTrue(theme.IsEditable);
            Assert.AreEqual(ThemeType.picture, theme.Type);
            CollectionAssert.AreEqual(File.ReadAllBytes(source), File.ReadAllBytes(theme.File));
            var stored = JsonStorage<ThemeModel>.LoadData(Path.Combine(folder, "theme.json"));
            Assert.AreEqual("picture.png", stored.File);
            Assert.AreEqual("picture.png", stored.Preview);
            Assert.AreEqual("Synthetic", stored.Name);
            Assert.AreEqual("Description", stored.Description);
            Assert.AreEqual(ThemeType.picture, stored.Type);
            AssertNoStages(parent);
        });
    }

    [TestMethod]
    public void LockedSourceDoesNotPublishOrLeaveOwnedStage()
    {
        InTemp((parent, root) =>
        {
            var source = MakeSource(parent);
            using (var held = new FileStream(source, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Assert.ThrowsExactly<IOException>(() => ThemeImportStorage.ImportPicture(root, source, "Synthetic", ""));
            Assert.IsFalse(Directory.Exists(root));
            AssertNoStages(parent);
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4 }, File.ReadAllBytes(source));
        });
    }

    [TestMethod]
    public void MetadataNameCollisionCannotOverwriteSourceOrPublish()
    {
        InTemp((parent, root) =>
        {
            var source = MakeSource(parent, "THEME.JSON");
            Assert.ThrowsExactly<InvalidDataException>(() => ThemeImportStorage.ImportPicture(root, source, "Synthetic", ""));
            Assert.IsFalse(Directory.Exists(root));
            AssertNoStages(parent);
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4 }, File.ReadAllBytes(source));
        });
    }

    [TestMethod]
    public void RepeatedImportDoesNotReplaceExistingTheme()
    {
        InTemp((parent, root) =>
        {
            var source = MakeSource(parent);
            var first = ThemeImportStorage.ImportPicture(root, source, "First", "");
            File.WriteAllBytes(source, new byte[] { 5, 6 });
            var second = ThemeImportStorage.ImportPicture(root, source, "Second", "");
            Assert.AreNotEqual(first.File, second.File);
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4 }, File.ReadAllBytes(first.File));
            CollectionAssert.AreEqual(new byte[] { 5, 6 }, File.ReadAllBytes(second.File));
            Assert.AreEqual(2, Directory.GetDirectories(root).Length);
            AssertNoStages(parent);
        });
    }

    [TestMethod]
    public void FailedImportDoesNotTouchExistingTheme()
    {
        InTemp((parent, root) =>
        {
            var source = MakeSource(parent);
            var first = ThemeImportStorage.ImportPicture(root, source, "First", "");
            var metadata = Path.Combine(Path.GetDirectoryName(first.File)!, "theme.json");
            var before = File.ReadAllBytes(metadata);
            using (var held = new FileStream(source, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Assert.ThrowsExactly<IOException>(() => ThemeImportStorage.ImportPicture(root, source, "Second", ""));
            Assert.AreEqual(1, Directory.GetDirectories(root).Length);
            CollectionAssert.AreEqual(before, File.ReadAllBytes(metadata));
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4 }, File.ReadAllBytes(first.File));
            AssertNoStages(parent);
        });
    }

    [TestMethod]
    public void NonDirectoryStagingParentIsPreserved()
    {
        InTemp((parent, root) =>
        {
            var source = MakeSource(parent);
            var occupied = Path.Combine(parent, ".theme-staging");
            File.WriteAllText(occupied, "retained");
            Assert.ThrowsExactly<InvalidDataException>(() => ThemeImportStorage.ImportPicture(root, source, "Synthetic", ""));
            Assert.AreEqual("retained", File.ReadAllText(occupied));
            Assert.IsFalse(Directory.Exists(root));
        });
    }
}
