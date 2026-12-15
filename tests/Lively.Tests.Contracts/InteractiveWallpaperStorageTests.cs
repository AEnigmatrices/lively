using Lively.Common.Helpers.Archive;
using Lively.Models;
using Lively.Models.Enums;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class InteractiveWallpaperStorageTests
{
    private static void InTemp(Action<string> test)
    {
        var parent = Directory.CreateTempSubdirectory("lively-interactive-stage-");
        try { test(parent.FullName); }
        finally { parent.Delete(true); }
    }

    private static string Installed(string root) => Path.Combine(root, "SaveData", "wptmp");
    private static string Staging(string root) => Path.Combine(root, "SaveData", "creation-staging");
    private static void AssertEmpty(string path) =>
        Assert.IsTrue(!Directory.Exists(path) || Directory.GetFileSystemEntries(path).Length == 0);

    private static void WritePortable(string stage)
    {
        File.WriteAllText(Path.Combine(stage, "content.html"), "synthetic");
        File.WriteAllText(Path.Combine(stage, "thumbnail.jpg"), "thumbnail");
        WallpaperFileTransfer.WriteMetadata(stage, new LivelyInfoModel
        {
            Type = WallpaperType.web, FileName = "content.html", Thumbnail = "thumbnail.jpg",
            Title = "Synthetic", IsAbsolutePath = false
        }, false);
    }

    [TestMethod]
    public void AllocationIsPrivateAndDistinct()
    {
        InTemp(root =>
        {
            var first = InteractiveWallpaperStorage.Allocate(root);
            var second = InteractiveWallpaperStorage.Allocate(root);
            Assert.AreEqual(Staging(root), Path.GetDirectoryName(first));
            Assert.AreNotEqual(first, second);
            AssertEmpty(Installed(root));
            Assert.AreEqual(first, InteractiveWallpaperStorage.RequireStage(root, first));
        });
    }

    [TestMethod]
    public void PortablePublicationPreservesIdentityAndCustomization()
    {
        InTemp(root =>
        {
            var stage = InteractiveWallpaperStorage.Allocate(root);
            WritePortable(stage);
            var properties = Directory.CreateDirectory(Path.Combine(root, "SaveData", "wpdata", Path.GetFileName(stage))).FullName;
            File.WriteAllText(Path.Combine(properties, "marker.txt"), "preserved");
            AssertEmpty(Installed(root));
            var published = InteractiveWallpaperStorage.Publish(root, stage);
            Assert.AreEqual(Installed(root), Path.GetDirectoryName(published));
            Assert.AreEqual(Path.GetFileName(stage), Path.GetFileName(published));
            Assert.IsFalse(Directory.Exists(stage));
            Assert.AreEqual("synthetic", File.ReadAllText(Path.Combine(published, "content.html")));
            Assert.AreEqual("preserved", File.ReadAllText(Path.Combine(properties, "marker.txt")));
            Assert.IsFalse(WallpaperMetadataPolicy.Read(published).IsAbsolutePath);
        });
    }

    [TestMethod]
    public void LinkedMetadataCannotPublishBeforeSave()
    {
        InTemp(root =>
        {
            var stage = InteractiveWallpaperStorage.Allocate(root);
            var source = Path.Combine(root, "source.png");
            File.WriteAllText(source, "original");
            WallpaperFileTransfer.WriteMetadata(stage, new LivelyInfoModel
            {
                Type = WallpaperType.picture, FileName = source, IsAbsolutePath = true
            }, false);
            Assert.ThrowsExactly<InvalidDataException>(() => InteractiveWallpaperStorage.Publish(root, stage));
            Assert.IsTrue(File.Exists(Path.Combine(stage, "LivelyInfo.json")));
            AssertEmpty(Installed(root));
            Assert.AreEqual("original", File.ReadAllText(source));
        });
    }

    [TestMethod]
    public void MissingReferencedAssetRetainsStage()
    {
        InTemp(root =>
        {
            var stage = InteractiveWallpaperStorage.Allocate(root);
            WritePortable(stage);
            File.Delete(Path.Combine(stage, "thumbnail.jpg"));
            Assert.ThrowsExactly<InvalidDataException>(() => InteractiveWallpaperStorage.Publish(root, stage));
            Assert.IsTrue(File.Exists(Path.Combine(stage, "content.html")));
            AssertEmpty(Installed(root));
        });
    }

    [TestMethod]
    public void PublicationDoesNotOverwriteExistingEntry()
    {
        InTemp(root =>
        {
            var stage = InteractiveWallpaperStorage.Allocate(root);
            WritePortable(stage);
            var existing = Directory.CreateDirectory(Path.Combine(Installed(root), Path.GetFileName(stage))).FullName;
            File.WriteAllText(Path.Combine(existing, "marker.txt"), "existing");
            Assert.ThrowsExactly<InvalidDataException>(() => InteractiveWallpaperStorage.Publish(root, stage));
            Assert.AreEqual("existing", File.ReadAllText(Path.Combine(existing, "marker.txt")));
            Assert.IsTrue(File.Exists(Path.Combine(stage, "content.html")));
        });
    }

    [TestMethod]
    public void OnlyDirectGuidStagesAreAdmitted()
    {
        InTemp(root =>
        {
            var stage = InteractiveWallpaperStorage.Allocate(root);
            var nested = Directory.CreateDirectory(Path.Combine(stage, Guid.NewGuid().ToString("N"))).FullName;
            var foreign = Directory.CreateDirectory(Path.Combine(Staging(root), "legacy")).FullName;
            var published = Directory.CreateDirectory(Path.Combine(Installed(root), Guid.NewGuid().ToString("N"))).FullName;
            Assert.ThrowsExactly<InvalidDataException>(() => InteractiveWallpaperStorage.RequireStage(root, nested));
            Assert.ThrowsExactly<InvalidDataException>(() => InteractiveWallpaperStorage.RequireStage(root, foreign));
            Assert.ThrowsExactly<InvalidDataException>(() => InteractiveWallpaperStorage.RequireStage(root, published));
        });
    }

    [TestMethod]
    public void RedirectedStageParentIsRejected()
    {
        InTemp(root =>
        {
            var target = Directory.CreateDirectory(Path.Combine(root, "external")).FullName;
            Directory.CreateDirectory(Path.GetDirectoryName(Staging(root))!);
            Directory.CreateSymbolicLink(Staging(root), target);
            try
            {
                Assert.ThrowsExactly<InvalidDataException>(() => InteractiveWallpaperStorage.Allocate(root));
                AssertEmpty(target);
                AssertEmpty(Installed(root));
            }
            finally { Directory.Delete(Staging(root)); }
        });
    }

    [TestMethod]
    public void PortableOnlineWallpaperPublishesWithoutLocalSource()
    {
        InTemp(root =>
        {
            var stage = InteractiveWallpaperStorage.Allocate(root);
            WallpaperFileTransfer.WriteMetadata(stage, new LivelyInfoModel
            {
                Type = WallpaperType.url, FileName = "https://example.invalid/", IsAbsolutePath = false
            }, false);
            var published = InteractiveWallpaperStorage.Publish(root, stage);
            Assert.AreEqual("https://example.invalid/", WallpaperMetadataPolicy.Read(published).FileName);
            Assert.IsFalse(Directory.Exists(stage));
        });
    }
}
