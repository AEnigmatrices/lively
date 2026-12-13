using Lively.Common.Helpers.Archive;
using Lively.Models;
using Lively.Models.Enums;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class WallpaperFileTransferTests
{
    private static void InTemp(Action<string, string> action)
    {
        var parent = Directory.CreateTempSubdirectory("wallpaper-transfer-");
        try
        {
            action(parent.CreateSubdirectory("source").FullName, parent.CreateSubdirectory("destination").FullName);
        }
        finally { parent.Delete(true); }
    }

    [TestMethod]
    public void ProjectCopyPreservesNestedContent()
    {
        InTemp((source, dest) =>
        {
            Directory.CreateDirectory(Path.Combine(source, "media"));
            File.WriteAllText(Path.Combine(source, "index.html"), "synthetic");
            File.WriteAllText(Path.Combine(source, "media", "data.txt"), "nested");
            WallpaperFileTransfer.CopyProject(source, dest);
            Assert.AreEqual("synthetic", File.ReadAllText(Path.Combine(dest, "index.html")));
            Assert.AreEqual("nested", File.ReadAllText(Path.Combine(dest, "media", "data.txt")));
        });
    }

    [TestMethod]
    public void ProjectCollisionRejectsBeforeCopy()
    {
        InTemp((source, dest) =>
        {
            File.WriteAllText(Path.Combine(source, "new.txt"), "new");
            File.WriteAllText(Path.Combine(source, "marker.txt"), "new");
            File.WriteAllText(Path.Combine(dest, "marker.txt"), "old");
            Assert.ThrowsExactly<InvalidDataException>(() => WallpaperFileTransfer.CopyProject(source, dest));
            Assert.IsFalse(File.Exists(Path.Combine(dest, "new.txt")));
            Assert.AreEqual("old", File.ReadAllText(Path.Combine(dest, "marker.txt")));
        });
    }

    [TestMethod]
    public void ProjectOverlapRejectsBeforeCopy()
    {
        InTemp((source, _) =>
        {
            var dest = Path.Combine(source, "nested");
            Assert.ThrowsExactly<InvalidDataException>(() => WallpaperFileTransfer.CopyProject(source, dest));
            Assert.IsFalse(Directory.Exists(dest));
        });
    }

    [TestMethod]
    public void ProjectDirectoryLinkRejectsBeforeCopy()
    {
        InTemp((source, dest) =>
        {
            var target = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(source)!, "other")).FullName;
            var link = Path.Combine(source, "redirected");
            Directory.CreateSymbolicLink(link, target);
            try
            {
                File.WriteAllText(Path.Combine(source, "index.html"), "synthetic");
                Assert.ThrowsExactly<InvalidDataException>(() => WallpaperFileTransfer.CopyProject(source, dest));
                Assert.AreEqual(0, Directory.GetFileSystemEntries(dest).Length);
            }
            finally { Directory.Delete(link); }
        });
    }

    [TestMethod]
    public void SingleFileCopyRefusesExistingDestination()
    {
        InTemp((source, dest) =>
        {
            var path = Path.Combine(source, "media.txt");
            File.WriteAllText(path, "new");
            File.WriteAllText(Path.Combine(dest, "media.txt"), "old");
            Assert.ThrowsExactly<InvalidDataException>(() => WallpaperFileTransfer.CopySingleFile(path, dest));
            Assert.AreEqual("old", File.ReadAllText(Path.Combine(dest, "media.txt")));
        });
    }

    private static LivelyInfoModel Metadata(string dest)
    {
        File.WriteAllText(Path.Combine(dest, "index.html"), "synthetic");
        return new LivelyInfoModel { Type = WallpaperType.web, FileName = "index.html", Title = "old" };
    }

    [TestMethod]
    public void MetadataReplacementPublishesCompleteNewDocument()
    {
        InTemp((_, dest) =>
        {
            var metadata = Metadata(dest);
            WallpaperFileTransfer.WriteMetadata(dest, metadata, false);
            metadata.Title = "new";
            WallpaperFileTransfer.WriteMetadata(dest, metadata, true);
            Assert.AreEqual("new", WallpaperMetadataPolicy.Read(dest).Title);
            Assert.AreEqual(0, Directory.GetFiles(dest, "*.metadata-pending").Length);
        });
    }

    [TestMethod]
    public void InvalidMetadataPreservesPreviousDocument()
    {
        InTemp((_, dest) =>
        {
            var metadata = Metadata(dest);
            WallpaperFileTransfer.WriteMetadata(dest, metadata, false);
            metadata.FileName = "missing.html";
            Assert.ThrowsExactly<InvalidDataException>(() => WallpaperFileTransfer.WriteMetadata(dest, metadata, true));
            Assert.AreEqual("index.html", WallpaperMetadataPolicy.Read(dest).FileName);
        });
    }

    [TestMethod]
    public void NewMetadataCannotReplaceExistingDocument()
    {
        InTemp((_, dest) =>
        {
            var metadata = Metadata(dest);
            WallpaperFileTransfer.WriteMetadata(dest, metadata, false);
            metadata.Title = "new";
            Assert.ThrowsExactly<InvalidDataException>(() => WallpaperFileTransfer.WriteMetadata(dest, metadata, false));
            Assert.AreEqual("old", WallpaperMetadataPolicy.Read(dest).Title);
        });
    }

    [TestMethod]
    public void MetadataWriterRejectsRedirectedTarget()
    {
        InTemp((source, dest) =>
        {
            var metadata = Metadata(dest);
            var target = Path.Combine(source, "marker.json");
            File.WriteAllText(target, "preserved");
            var link = Path.Combine(dest, "LivelyInfo.json");
            File.CreateSymbolicLink(link, target);
            try
            {
                Assert.ThrowsExactly<InvalidDataException>(() => WallpaperFileTransfer.WriteMetadata(dest, metadata, true));
                Assert.AreEqual("preserved", File.ReadAllText(target));
            }
            finally { File.Delete(link); }
        });
    }
}
