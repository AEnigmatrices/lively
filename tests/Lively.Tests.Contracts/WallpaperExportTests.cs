using Lively.Common.Helpers.Archive;
using Lively.Models;
using Lively.Models.Enums;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class WallpaperExportTests
{
    private static void InTemp(Action<string, string, string> action)
    {
        var parent = Directory.CreateTempSubdirectory("wallpaper-export-");
        try
        {
            var source = parent.CreateSubdirectory("source").FullName;
            var output = parent.CreateSubdirectory("output").FullName;
            action(source, Path.Combine(output, "export.zip"), Path.Combine(output, "imported"));
        }
        finally { parent.Delete(true); }
    }

    [TestMethod]
    public void NestedPortableExportRoundTripsFromMetadataRoot()
    {
        InTemp((source, zip, dest) =>
        {
            Directory.CreateDirectory(Path.Combine(source, "media"));
            File.WriteAllText(Path.Combine(source, "media", "index.html"), "synthetic");
            File.WriteAllText(Path.Combine(source, "thumb.jpg"), "thumbnail");
            WallpaperFileTransfer.WriteMetadata(source, new LivelyInfoModel
            {
                Type = WallpaperType.web, FileName = "media/index.html", Thumbnail = "thumb.jpg", Title = "Synthetic"
            }, false);
            ZipCreate.ExportWallpaper(source, zip);
            ZipExtract.ZipExtractFile(zip, dest, true);
            Assert.AreEqual("synthetic", File.ReadAllText(Path.Combine(dest, "media", "index.html")));
            Assert.AreEqual("thumbnail", File.ReadAllText(Path.Combine(dest, "thumb.jpg")));
            Assert.AreEqual("media/index.html", WallpaperMetadataPolicy.Read(dest).FileName);
            Assert.AreEqual(0, Directory.GetFiles(Path.GetDirectoryName(zip)!, "*.zip-pending").Length);
        });
    }

    [TestMethod]
    public void OnlineExportHasPortableMetadataWithoutUnrelatedFiles()
    {
        InTemp((source, zip, dest) =>
        {
            File.WriteAllText(Path.Combine(source, "unrelated.txt"), "synthetic");
            WallpaperFileTransfer.WriteMetadata(source, new LivelyInfoModel
            {
                Type = WallpaperType.url, FileName = "https://example.invalid/", IsAbsolutePath = true
            }, false);
            ZipCreate.ExportWallpaper(source, zip);
            ZipExtract.ZipExtractFile(zip, dest, true);
            Assert.IsFalse(WallpaperMetadataPolicy.Read(dest).IsAbsolutePath);
            Assert.AreEqual("https://example.invalid/", WallpaperMetadataPolicy.Read(dest).FileName);
            Assert.IsFalse(File.Exists(Path.Combine(dest, "unrelated.txt")));
        });
    }

    [TestMethod]
    public void LinkedMediaExportCopiesOnlySelectedSource()
    {
        InTemp((source, zip, dest) =>
        {
            var media = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(source)!, "media")).FullName;
            var video = Path.Combine(media, "video.mp4");
            File.WriteAllText(video, "synthetic");
            File.WriteAllText(Path.Combine(media, "unrelated.txt"), "unrelated");
            WallpaperFileTransfer.WriteMetadata(source, new LivelyInfoModel
            {
                Type = WallpaperType.video, FileName = video, IsAbsolutePath = true
            }, false);
            ZipCreate.ExportWallpaper(source, zip);
            ZipExtract.ZipExtractFile(zip, dest, true);
            Assert.AreEqual("video.mp4", WallpaperMetadataPolicy.Read(dest).FileName);
            Assert.AreEqual("synthetic", File.ReadAllText(Path.Combine(dest, "video.mp4")));
            Assert.IsFalse(File.Exists(Path.Combine(dest, "unrelated.txt")));
        });
    }

    [TestMethod]
    public void ExistingExportIsPreserved()
    {
        InTemp((source, zip, _) =>
        {
            File.WriteAllText(Path.Combine(source, "file.txt"), "synthetic");
            File.WriteAllText(zip, "preserved");
            Assert.ThrowsExactly<InvalidDataException>(() => ZipCreate.CreateZip(zip, new List<string> { source }));
            Assert.AreEqual("preserved", File.ReadAllText(zip));
            Assert.AreEqual(0, Directory.GetFiles(Path.GetDirectoryName(zip)!, "*.zip-pending").Length);
        });
    }

    [TestMethod]
    public void ExportInsideSourceRejected()
    {
        InTemp((source, _, _) =>
        {
            File.WriteAllText(Path.Combine(source, "file.txt"), "synthetic");
            var output = Path.Combine(source, "export.zip");
            Assert.ThrowsExactly<InvalidDataException>(() => ZipCreate.CreateZip(output, new List<string> { source }));
            Assert.IsFalse(File.Exists(output));
        });
    }

    [TestMethod]
    public void RedirectedSourceRejectedBeforeOutput()
    {
        InTemp((source, zip, _) =>
        {
            var external = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(source)!, "other")).FullName;
            File.WriteAllText(Path.Combine(external, "marker.txt"), "preserved");
            var link = Path.Combine(source, "redirected");
            Directory.CreateSymbolicLink(link, external);
            try
            {
                Assert.ThrowsExactly<InvalidDataException>(() => ZipCreate.CreateZip(zip, new List<string> { source }));
                Assert.IsFalse(File.Exists(zip));
                Assert.AreEqual(0, Directory.GetFileSystemEntries(Path.GetDirectoryName(zip)!).Length);
            }
            finally { Directory.Delete(link); }
        });
    }

    [TestMethod]
    public void DuplicateOutputNamesRejectedBeforeOutput()
    {
        InTemp((source, zip, _) =>
        {
            var second = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(source)!, "second")).FullName;
            File.WriteAllText(Path.Combine(source, "file.txt"), "one");
            File.WriteAllText(Path.Combine(second, "File.txt"), "two");
            Assert.ThrowsExactly<InvalidDataException>(() => ZipCreate.CreateZip(zip, new List<string> { source, second }));
            Assert.IsFalse(File.Exists(zip));
        });
    }

    [TestMethod]
    public void ExplicitSourceOutsideDeclaredRootRejected()
    {
        InTemp((source, zip, _) =>
        {
            var outside = Path.Combine(Path.GetDirectoryName(source)!, "outside.txt");
            File.WriteAllText(outside, "synthetic");
            Assert.ThrowsExactly<InvalidDataException>(() => ZipCreate.CreateZip(zip,
                new List<ZipCreate.FileData> { new() { ParentDirectory = source, Files = new List<string> { outside } } }));
            Assert.IsFalse(File.Exists(zip));
        });
    }

    [TestMethod]
    public void RedirectedOutputParentRejected()
    {
        InTemp((source, zip, _) =>
        {
            File.WriteAllText(Path.Combine(source, "file.txt"), "synthetic");
            var outputParent = Path.GetDirectoryName(zip)!;
            var link = Path.Combine(Path.GetDirectoryName(source)!, "redirected");
            Directory.CreateSymbolicLink(link, outputParent);
            try
            {
                Assert.ThrowsExactly<InvalidDataException>(() => ZipCreate.CreateZip(Path.Combine(link, "export.zip"), new List<string> { source }));
                Assert.AreEqual(0, Directory.GetFileSystemEntries(outputParent).Length);
            }
            finally { Directory.Delete(link); }
        });
    }
}
