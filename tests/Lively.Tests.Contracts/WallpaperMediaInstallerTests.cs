using Lively.Common.Helpers.Archive;
using Lively.Models;
using Lively.Models.Enums;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class WallpaperMediaInstallerTests
{
    private static async Task InTemp(Func<string, Task> test)
    {
        var parent = Directory.CreateTempSubdirectory("lively-media-stage-");
        try { await test(parent.FullName); }
        finally { parent.Delete(true); }
    }

    private static string Installed(string root) => Path.Combine(root, "SaveData", "wptmp");
    private static string Staging(string root) => Path.Combine(root, "SaveData", "media-staging");
    private static void AssertEmpty(string path) =>
        Assert.IsTrue(!Directory.Exists(path) || Directory.GetFileSystemEntries(path).Length == 0);

    private static LivelyInfoModel Populate(string stage, string source)
    {
        WallpaperFileTransfer.CopySingleFile(source, stage);
        File.WriteAllText(Path.Combine(stage, "thumbnail.jpg"), "synthetic thumbnail");
        var metadata = new LivelyInfoModel
        {
            Title = "Synthetic",
            Type = WallpaperType.picture,
            FileName = Path.GetFileName(source),
            Thumbnail = "thumbnail.jpg",
            IsAbsolutePath = false
        };
        WallpaperFileTransfer.WriteMetadata(stage, metadata, false);
        return metadata;
    }

    [TestMethod]
    public async Task CompletePortablePackageIsPublishedOnlyAfterPopulation()
    {
        await InTemp(async root =>
        {
            var source = Path.Combine(root, "source.png");
            File.WriteAllText(source, "original");
            var path = await WallpaperMediaInstaller.InstallAsync(root, stage =>
            {
                Assert.AreEqual(Staging(root), Path.GetDirectoryName(stage));
                AssertEmpty(Installed(root));
                var metadata = Populate(stage, source);
                AssertEmpty(Installed(root));
                return Task.FromResult(metadata);
            });
            Assert.AreEqual(Installed(root), Path.GetDirectoryName(path));
            Assert.AreEqual("original", File.ReadAllText(Path.Combine(path, "source.png")));
            Assert.AreEqual("original", File.ReadAllText(source));
            Assert.AreEqual("synthetic thumbnail", File.ReadAllText(Path.Combine(path, "thumbnail.jpg")));
            Assert.IsFalse(WallpaperMetadataPolicy.Read(path).IsAbsolutePath);
            AssertEmpty(Staging(root));
        });
    }

    [TestMethod]
    public async Task PopulationFailureRemovesOnlyOwnedStage()
    {
        await InTemp(async root =>
        {
            var existing = Directory.CreateDirectory(Path.Combine(Installed(root), "existing")).FullName;
            var unrelated = Directory.CreateDirectory(Path.Combine(Staging(root), "unrelated")).FullName;
            File.WriteAllText(Path.Combine(existing, "marker.txt"), "existing");
            File.WriteAllText(Path.Combine(unrelated, "marker.txt"), "unrelated");
            await Assert.ThrowsExactlyAsync<IOException>(() => WallpaperMediaInstaller.InstallAsync(root, stage =>
            {
                File.WriteAllText(Path.Combine(stage, "partial.png"), "partial");
                return Task.FromException<LivelyInfoModel>(new IOException("Synthetic population failure."));
            }));
            Assert.AreEqual(1, Directory.GetDirectories(Installed(root)).Length);
            Assert.AreEqual(1, Directory.GetDirectories(Staging(root)).Length);
            Assert.AreEqual("existing", File.ReadAllText(Path.Combine(existing, "marker.txt")));
            Assert.AreEqual("unrelated", File.ReadAllText(Path.Combine(unrelated, "marker.txt")));
        });
    }

    [TestMethod]
    public async Task AbsoluteMetadataCannotPublishMedia()
    {
        await InTemp(async root =>
        {
            var source = Path.Combine(root, "source.png");
            File.WriteAllText(source, "original");
            await Assert.ThrowsExactlyAsync<InvalidDataException>(() => WallpaperMediaInstaller.InstallAsync(root, stage =>
            {
                var metadata = new LivelyInfoModel { Type = WallpaperType.picture, FileName = source, IsAbsolutePath = true };
                WallpaperFileTransfer.WriteMetadata(stage, metadata, false);
                return Task.FromResult(metadata);
            }));
            AssertEmpty(Installed(root));
            AssertEmpty(Staging(root));
            Assert.AreEqual("original", File.ReadAllText(source));
        });
    }

    [TestMethod]
    public async Task MissingAssetAfterPopulationPreventsPublication()
    {
        await InTemp(async root =>
        {
            var source = Path.Combine(root, "source.png");
            File.WriteAllText(source, "original");
            await Assert.ThrowsExactlyAsync<InvalidDataException>(() => WallpaperMediaInstaller.InstallAsync(root, stage =>
            {
                var metadata = Populate(stage, source);
                File.Delete(Path.Combine(stage, "thumbnail.jpg"));
                return Task.FromResult(metadata);
            }));
            AssertEmpty(Installed(root));
            AssertEmpty(Staging(root));
            Assert.AreEqual("original", File.ReadAllText(source));
        });
    }

    [TestMethod]
    public async Task CancellationBeforeCommitDoesNotPublish()
    {
        await InTemp(async root =>
        {
            using var cancellation = new CancellationTokenSource();
            var source = Path.Combine(root, "source.png");
            File.WriteAllText(source, "original");
            await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => WallpaperMediaInstaller.InstallAsync(root, stage =>
            {
                var metadata = Populate(stage, source);
                cancellation.Cancel();
                return Task.FromResult(metadata);
            }, cancellation.Token));
            AssertEmpty(Installed(root));
            AssertEmpty(Staging(root));
        });
    }

    [TestMethod]
    public async Task PreCancelledImportDoesNotAllocateStage()
    {
        await InTemp(async root =>
        {
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => WallpaperMediaInstaller.InstallAsync(root,
                _ => throw new InvalidOperationException("Population must not run."), cancellation.Token));
            Assert.IsFalse(Directory.Exists(Staging(root)));
        });
    }

    [TestMethod]
    public async Task RedirectedStagingParentIsRejectedWithoutWriting()
    {
        await InTemp(async root =>
        {
            var outside = Directory.CreateDirectory(Path.Combine(root, "outside")).FullName;
            Directory.CreateDirectory(Path.GetDirectoryName(Staging(root))!);
            Directory.CreateSymbolicLink(Staging(root), outside);
            try
            {
                await Assert.ThrowsExactlyAsync<InvalidDataException>(() => WallpaperMediaInstaller.InstallAsync(root,
                    _ => throw new InvalidOperationException("Population must not run.")));
                AssertEmpty(outside);
                AssertEmpty(Installed(root));
            }
            finally { Directory.Delete(Staging(root)); }
        });
    }

    [TestMethod]
    public async Task RepeatedImportsNeverOverwritePublishedEntry()
    {
        await InTemp(async root =>
        {
            var source = Path.Combine(root, "source.png");
            File.WriteAllText(source, "first");
            var first = await WallpaperMediaInstaller.InstallAsync(root, stage => Task.FromResult(Populate(stage, source)));
            File.WriteAllText(source, "second");
            var second = await WallpaperMediaInstaller.InstallAsync(root, stage => Task.FromResult(Populate(stage, source)));
            Assert.AreNotEqual(first, second);
            Assert.AreEqual("first", File.ReadAllText(Path.Combine(first, "source.png")));
            Assert.AreEqual("second", File.ReadAllText(Path.Combine(second, "source.png")));
            AssertEmpty(Staging(root));
        });
    }
}
