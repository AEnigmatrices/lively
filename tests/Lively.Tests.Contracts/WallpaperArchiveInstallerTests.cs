using System.IO.Compression;
using System.Text.Json;
using Lively.Common.Helpers.Archive;
using Lively.Models;
using Lively.Models.Enums;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class WallpaperArchiveInstallerTests
{
    private static string MakeArchive(DirectoryInfo parent, LivelyInfoModel metadata)
    {
        var path = Path.Combine(parent.FullName, "sample.zip");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        using (var writer = new StreamWriter(zip.CreateEntry("LivelyInfo.json").Open()))
            writer.Write(JsonSerializer.Serialize(metadata));
        using (var writer = new StreamWriter(zip.CreateEntry("media/content.html").Open()))
            writer.Write("synthetic");
        return path;
    }

    private static LivelyInfoModel Metadata() => new()
    {
        Type = WallpaperType.web, FileName = "media/content.html", Title = "Synthetic"
    };

    private static void AssertNotPublished(string root)
    {
        var installed = Path.Combine(root, "wallpapers");
        var staging = Path.Combine(root, "SaveData", "archive-staging");
        Assert.IsTrue(!Directory.Exists(installed) || Directory.GetFileSystemEntries(installed).Length == 0);
        Assert.IsTrue(!Directory.Exists(staging) || Directory.GetFileSystemEntries(staging).Length == 0);
    }

    [TestMethod]
    public void ValidPackagePublishesOnlyCompletedDirectory()
    {
        var parent = Directory.CreateTempSubdirectory("wallpaper-stage-");
        try
        {
            var root = Path.Combine(parent.FullName, "library");
            var zip = MakeArchive(parent, Metadata());
            var result = WallpaperArchiveInstaller.InstallIntoLibrary(zip, root);
            Assert.AreEqual(Path.Combine(root, "wallpapers"), Path.GetDirectoryName(result));
            Assert.AreEqual("synthetic", File.ReadAllText(Path.Combine(result, "media", "content.html")));
            Assert.AreEqual(1, Directory.GetDirectories(Path.Combine(root, "wallpapers")).Length);
            Assert.AreEqual(0, Directory.GetFileSystemEntries(Path.Combine(root, "SaveData", "archive-staging")).Length);
        }
        finally { parent.Delete(true); }
    }

    [TestMethod]
    [DataRow("missing.html")]
    [DataRow("../marker.txt")]
    [DataRow("C:marker.txt")]
    [DataRow("media")]
    public void InvalidFileReferenceLeavesNoInstalledEntry(string reference)
    {
        var parent = Directory.CreateTempSubdirectory("wallpaper-ref-");
        try
        {
            var root = Path.Combine(parent.FullName, "library");
            var metadata = Metadata();
            metadata.FileName = reference;
            var zip = MakeArchive(parent, metadata);
            Assert.ThrowsExactly<InvalidDataException>(() => WallpaperArchiveInstaller.InstallIntoLibrary(zip, root));
            AssertNotPublished(root);
        }
        finally { parent.Delete(true); }
    }

    [TestMethod]
    public void AbsoluteFlagIsRejected()
    {
        var parent = Directory.CreateTempSubdirectory("wallpaper-absolute-");
        try
        {
            var root = Path.Combine(parent.FullName, "library");
            var metadata = Metadata();
            metadata.IsAbsolutePath = true;
            var zip = MakeArchive(parent, metadata);
            Assert.ThrowsExactly<InvalidDataException>(() => WallpaperArchiveInstaller.InstallIntoLibrary(zip, root));
            AssertNotPublished(root);
        }
        finally { parent.Delete(true); }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void InvalidOptionalAssetReferenceIsRejected(bool thumbnail)
    {
        var parent = Directory.CreateTempSubdirectory("wallpaper-asset-");
        try
        {
            var root = Path.Combine(parent.FullName, "library");
            var metadata = Metadata();
            if (thumbnail) metadata.Thumbnail = "../marker.txt";
            else metadata.Preview = "missing.gif";
            var zip = MakeArchive(parent, metadata);
            Assert.ThrowsExactly<InvalidDataException>(() => WallpaperArchiveInstaller.InstallIntoLibrary(zip, root));
            AssertNotPublished(root);
        }
        finally { parent.Delete(true); }
    }

    [TestMethod]
    [DataRow("https://example.invalid/", true)]
    [DataRow("file:///C:/marker.txt", false)]
    public void OnlinePackageRequiresHttpOrHttps(string address, bool accepted)
    {
        var parent = Directory.CreateTempSubdirectory("wallpaper-url-");
        try
        {
            var root = Path.Combine(parent.FullName, "library");
            var metadata = Metadata();
            metadata.Type = WallpaperType.url;
            metadata.FileName = address;
            var zip = MakeArchive(parent, metadata);
            if (accepted)
                Assert.IsTrue(Directory.Exists(WallpaperArchiveInstaller.InstallIntoLibrary(zip, root)));
            else
            {
                Assert.ThrowsExactly<InvalidDataException>(() => WallpaperArchiveInstaller.InstallIntoLibrary(zip, root));
                AssertNotPublished(root);
            }
        }
        finally { parent.Delete(true); }
    }

    [TestMethod]
    public void PreCancelledInstallLeavesNoLibrary()
    {
        var parent = Directory.CreateTempSubdirectory("wallpaper-cancel-");
        try
        {
            var root = Path.Combine(parent.FullName, "library");
            var zip = MakeArchive(parent, Metadata());
            using var cancel = new CancellationTokenSource();
            cancel.Cancel();
            Assert.ThrowsExactly<OperationCanceledException>(() => WallpaperArchiveInstaller.InstallIntoLibrary(zip, root, cancel.Token));
            Assert.IsFalse(Directory.Exists(root));
        }
        finally { parent.Delete(true); }
    }

    [TestMethod]
    public void InvalidPackageDoesNotTouchExistingLibraryEntry()
    {
        var parent = Directory.CreateTempSubdirectory("wallpaper-existing-");
        try
        {
            var root = parent.CreateSubdirectory("library").FullName;
            var existing = Directory.CreateDirectory(Path.Combine(root, "wallpapers", "existing"));
            var marker = Path.Combine(existing.FullName, "marker.txt");
            File.WriteAllText(marker, "preserved");
            var metadata = Metadata();
            metadata.FileName = "missing.html";
            var zip = MakeArchive(parent, metadata);
            Assert.ThrowsExactly<InvalidDataException>(() => WallpaperArchiveInstaller.InstallIntoLibrary(zip, root));
            Assert.AreEqual("preserved", File.ReadAllText(marker));
            Assert.AreEqual(1, Directory.GetDirectories(Path.Combine(root, "wallpapers")).Length);
            Assert.AreEqual(0, Directory.GetFileSystemEntries(Path.Combine(root, "SaveData", "archive-staging")).Length);
        }
        finally { parent.Delete(true); }
    }

    [TestMethod]
    public void CustomConfiguredRootIsRejectedWithoutCreatingIt()
    {
        var parent = Directory.CreateTempSubdirectory("wallpaper-custom-");
        try
        {
            var root = Path.Combine(parent.FullName, "library");
            Assert.ThrowsExactly<InvalidDataException>(() => WallpaperArchiveInstaller.RequireDefaultLibrary(root));
            Assert.IsFalse(Directory.Exists(root));
        }
        finally { parent.Delete(true); }
    }
}
