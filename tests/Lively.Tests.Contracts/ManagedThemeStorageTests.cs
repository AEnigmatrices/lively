using Lively.Common.Helpers.Archive;
using Lively.Common.Helpers.Storage;
using Lively.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class ManagedThemeStorageTests
{
    private static void InTemp(Action<string, string, string> action)
    {
        var parent = Directory.CreateTempSubdirectory("lively-theme-managed-");
        try
        {
            var root = parent.CreateSubdirectory("Themes").FullName;
            var entry = Directory.CreateDirectory(Path.Combine(root, "legacy")).FullName;
            Directory.CreateDirectory(Path.Combine(entry, "images"));
            File.WriteAllText(Path.Combine(entry, "images", "asset.png"), "synthetic");
            Write(entry, "images/asset.png", "images/asset.png");
            action(parent.FullName, root, entry);
        }
        finally { parent.Delete(true); }
    }

    private static void Write(string entry, string asset, string? preview) =>
        JsonStorage<ThemeModel>.StoreData(Path.Combine(entry, "theme.json"),
            new ThemeModel { Name = "Legacy", File = asset, Preview = preview, Type = ThemeType.picture });

    [TestMethod]
    public void NestedPortableAssetsPreserveEntryIdentity()
    {
        InTemp((_, root, entry) =>
        {
            var theme = ManagedThemeStorage.ReadManaged(root, entry);
            Assert.AreEqual(entry, theme.DirectoryPath);
            Assert.AreEqual(Path.Combine(entry, "images", "asset.png"), theme.File);
            Assert.AreEqual(theme.File, theme.Preview);
            Assert.IsTrue(theme.IsEditable);
            var json = Newtonsoft.Json.JsonConvert.SerializeObject(theme);
            Assert.IsFalse(json.Contains("DirectoryPath"));
            Assert.IsFalse(json.Contains("IsEditable"));
        });
    }

    [TestMethod]
    public void MissingOptionalPreviewUsesLegacyFallback()
    {
        InTemp((_, root, entry) =>
        {
            Write(entry, "images/asset.png", null);
            var theme = ManagedThemeStorage.ReadManaged(root, entry);
            Assert.AreEqual(theme.File, theme.Preview);
            Write(entry, "images/asset.png", "missing.jpg");
            Assert.AreEqual(Path.Combine(entry, "missing.jpg"), ManagedThemeStorage.ReadManaged(root, entry).Preview);
        });
    }

    [TestMethod]
    public void NonContainedAssetAndPreviewAreRejected()
    {
        InTemp((parent, root, entry) =>
        {
            var outside = Path.Combine(parent, "outside.png");
            File.WriteAllText(outside, "preserved");
            Write(entry, outside, "images/asset.png");
            Assert.ThrowsExactly<InvalidDataException>(() => ManagedThemeStorage.ReadManaged(root, entry));
            Write(entry, "images/asset.png", "../outside.png");
            Assert.ThrowsExactly<InvalidDataException>(() => ManagedThemeStorage.ReadManaged(root, entry));
            Assert.AreEqual("preserved", File.ReadAllText(outside));
        });
    }

    [TestMethod]
    public void EmbeddedThemeIsNotEditableOrRetirableAsManagedTheme()
    {
        InTemp((parent, root, _) =>
        {
            var wallpaper = Directory.CreateDirectory(Path.Combine(parent, "wallpaper")).FullName;
            var embedded = Directory.CreateDirectory(Path.Combine(wallpaper, "lively_theme")).FullName;
            File.WriteAllText(Path.Combine(embedded, "asset.png"), "synthetic");
            Write(embedded, "asset.png", "asset.png");
            var theme = ManagedThemeStorage.ReadEmbedded(wallpaper);
            Assert.IsFalse(theme.IsEditable);
            Assert.AreEqual(embedded, theme.DirectoryPath);
            Assert.ThrowsExactly<InvalidDataException>(() => ManagedThemeStorage.Retire(root, embedded));
            Assert.IsTrue(File.Exists(theme.File));
        });
    }

    [TestMethod]
    public void RetirementPreservesWholeEntryAndExternalData()
    {
        InTemp((parent, root, entry) =>
        {
            var outside = Path.Combine(parent, "outside.txt");
            File.WriteAllText(outside, "preserved");
            var moved = ManagedThemeStorage.Retire(root, entry);
            Assert.IsFalse(Directory.Exists(entry));
            Assert.AreEqual("legacy", Path.GetFileName(moved));
            Assert.AreEqual("synthetic", File.ReadAllText(Path.Combine(moved, "images", "asset.png")));
            Assert.IsTrue(File.Exists(Path.Combine(moved, "theme.json")));
            Assert.AreEqual("preserved", File.ReadAllText(outside));
            Assert.IsTrue(moved.StartsWith(Path.Combine(parent, ".theme-removed") + Path.DirectorySeparatorChar));
        });
    }

    [TestMethod]
    public void RootAndNestedAssetFolderCannotBeRetired()
    {
        InTemp((_, root, entry) =>
        {
            Assert.ThrowsExactly<InvalidDataException>(() => ManagedThemeStorage.Retire(root, root));
            Assert.ThrowsExactly<InvalidDataException>(() => ManagedThemeStorage.Retire(root, Path.Combine(entry, "images")));
            Assert.IsTrue(File.Exists(Path.Combine(entry, "images", "asset.png")));
        });
    }

    [TestMethod]
    public void FailedRetirementLeavesOriginalEntryIntact()
    {
        InTemp((parent, root, entry) =>
        {
            File.WriteAllText(Path.Combine(parent, ".theme-removed"), "occupied");
            Assert.ThrowsExactly<InvalidDataException>(() => ManagedThemeStorage.Retire(root, entry));
            Assert.IsTrue(File.Exists(Path.Combine(entry, "theme.json")));
            Assert.AreEqual("occupied", File.ReadAllText(Path.Combine(parent, ".theme-removed")));
        });
    }

    [TestMethod]
    public void InvalidMetadataAndMissingAssetAreRejected()
    {
        InTemp((_, root, entry) =>
        {
            File.WriteAllText(Path.Combine(entry, "theme.json"), "null");
            Assert.ThrowsExactly<InvalidDataException>(() => ManagedThemeStorage.ReadManaged(root, entry));
            Write(entry, "missing.png", null);
            Assert.ThrowsExactly<InvalidDataException>(() => ManagedThemeStorage.ReadManaged(root, entry));
        });
    }
}
