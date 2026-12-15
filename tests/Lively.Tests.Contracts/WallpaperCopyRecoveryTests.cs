using Lively.Common.Helpers.Archive;
using Lively.Models;
using Lively.Models.Enums;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class WallpaperCopyRecoveryTests
{
    private static void InTemp(Action<string, string> test)
    {
        var parent = Directory.CreateTempSubdirectory("lively-copy-recovery-");
        try { test(parent.CreateSubdirectory("source").FullName, parent.CreateSubdirectory("dest").FullName); }
        finally { parent.Delete(true); }
    }

    private static LivelyInfoModel Linked(string source, string dest)
    {
        File.WriteAllText(Path.Combine(source, "index.html"), "synthetic");
        var metadata = new LivelyInfoModel
        {
            Type = WallpaperType.web, FileName = Path.Combine(source, "index.html"),
            Title = "Original", IsAbsolutePath = true, AppVersion = "1.2.3"
        };
        WallpaperFileTransfer.WriteMetadata(dest, metadata, false);
        return metadata;
    }

    [TestMethod]
    public void LockedProjectFileRollsBackCreatedPathsAndAllowsRetry()
    {
        InTemp((source, dest) =>
        {
            Directory.CreateDirectory(Path.Combine(source, "nested"));
            File.WriteAllText(Path.Combine(source, "nested", "locked.txt"), "locked");
            File.WriteAllText(Path.Combine(source, "first.txt"), "first");
            File.WriteAllText(Path.Combine(dest, "existing.txt"), "preserved");
            using (var held = new FileStream(Path.Combine(source, "nested", "locked.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Assert.ThrowsExactly<IOException>(() => WallpaperFileTransfer.CopyProject(source, dest));
            CollectionAssert.AreEqual(new[] { "existing.txt" }, Directory.GetFileSystemEntries(dest).Select(Path.GetFileName).ToArray());
            WallpaperFileTransfer.CopyProject(source, dest);
            Assert.AreEqual("locked", File.ReadAllText(Path.Combine(dest, "nested", "locked.txt")));
            Assert.AreEqual("preserved", File.ReadAllText(Path.Combine(dest, "existing.txt")));
        });
    }

    [TestMethod]
    public void PortableCommitPreservesRootRelativeLayoutAndOriginalDraft()
    {
        InTemp((source, dest) =>
        {
            var metadata = Linked(source, dest);
            Directory.CreateDirectory(Path.Combine(source, "media"));
            File.WriteAllText(Path.Combine(source, "media", "data.txt"), "nested");
            File.WriteAllText(Path.Combine(source, "LivelyProperties.json"), "{}");
            var committed = WallpaperFileTransfer.ConvertLinkedPackage(dest, metadata);
            Assert.IsTrue(metadata.IsAbsolutePath);
            Assert.AreEqual(Path.Combine(source, "index.html"), metadata.FileName);
            Assert.IsFalse(committed.IsAbsolutePath);
            Assert.AreEqual("index.html", committed.FileName);
            Assert.AreEqual("1.2.3", committed.AppVersion);
            Assert.AreEqual("nested", File.ReadAllText(Path.Combine(dest, "media", "data.txt")));
            Assert.IsTrue(File.Exists(Path.Combine(dest, "LivelyProperties.json")));
            Assert.IsFalse(WallpaperMetadataPolicy.Read(dest).IsAbsolutePath);
        });
    }

    [TestMethod]
    public void OversizedMetadataRollsBackCopiesAndPreservesPreviousDocument()
    {
        InTemp((source, dest) =>
        {
            var metadata = Linked(source, dest);
            var target = Path.Combine(dest, "LivelyInfo.json");
            var before = File.ReadAllBytes(target);
            Directory.CreateDirectory(Path.Combine(source, "nested"));
            File.WriteAllText(Path.Combine(source, "nested", "data.txt"), "nested");
            metadata.Title = new string('x', 1024 * 1024 + 1);
            Assert.ThrowsExactly<InvalidDataException>(() => WallpaperFileTransfer.ConvertLinkedPackage(dest, metadata));
            CollectionAssert.AreEqual(before, File.ReadAllBytes(target));
            Assert.IsFalse(File.Exists(Path.Combine(dest, "index.html")));
            Assert.IsFalse(Directory.Exists(Path.Combine(dest, "nested")));
            Assert.IsTrue(metadata.IsAbsolutePath);
            metadata.Title = "Retry";
            Assert.AreEqual("Retry", WallpaperFileTransfer.ConvertLinkedPackage(dest, metadata).Title);
        });
    }

    [TestMethod]
    public void LockedMetadataRetainsOldDocumentAndAllowsRetry()
    {
        InTemp((source, dest) =>
        {
            var metadata = Linked(source, dest);
            var target = Path.Combine(dest, "LivelyInfo.json");
            var before = File.ReadAllBytes(target);
            using (var held = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read))
                Assert.ThrowsExactly<IOException>(() => WallpaperFileTransfer.ConvertLinkedPackage(dest, metadata));
            CollectionAssert.AreEqual(before, File.ReadAllBytes(target));
            Assert.IsFalse(File.Exists(Path.Combine(dest, "index.html")));
            Assert.IsTrue(metadata.IsAbsolutePath);
            Assert.IsFalse(WallpaperFileTransfer.ConvertLinkedPackage(dest, metadata).IsAbsolutePath);
        });
    }

    [TestMethod]
    public void MediaMetadataFailureRollsBackCopiedAssetOnly()
    {
        InTemp((source, dest) =>
        {
            var picture = Path.Combine(source, "picture.png");
            File.WriteAllText(picture, "original");
            var metadata = new LivelyInfoModel { Type = WallpaperType.picture, FileName = picture, IsAbsolutePath = true };
            WallpaperFileTransfer.WriteMetadata(dest, metadata, false);
            File.WriteAllText(Path.Combine(dest, "thumbnail.jpg"), "preserved");
            metadata.Thumbnail = Path.Combine(dest, "thumbnail.jpg");
            metadata.Title = new string('x', 1024 * 1024 + 1);
            Assert.ThrowsExactly<InvalidDataException>(() => WallpaperFileTransfer.ConvertLinkedPackage(dest, metadata));
            Assert.IsFalse(File.Exists(Path.Combine(dest, "picture.png")));
            Assert.AreEqual("preserved", File.ReadAllText(Path.Combine(dest, "thumbnail.jpg")));
            Assert.AreEqual("original", File.ReadAllText(picture));
        });
    }

    [TestMethod]
    public void ExistingCollisionRemainsUntouchedOnConversionFailure()
    {
        InTemp((source, dest) =>
        {
            var metadata = Linked(source, dest);
            File.WriteAllText(Path.Combine(dest, "index.html"), "existing");
            Assert.ThrowsExactly<InvalidDataException>(() => WallpaperFileTransfer.ConvertLinkedPackage(dest, metadata));
            Assert.AreEqual("existing", File.ReadAllText(Path.Combine(dest, "index.html")));
            Assert.IsTrue(WallpaperMetadataPolicy.Read(dest).IsAbsolutePath);
        });
    }
}
