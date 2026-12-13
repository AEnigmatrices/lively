using Lively.Common.Helpers.Archive;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class StartupStoragePolicyTests
{
    private static void InTemp(Action<string, string> action)
    {
        var parent = Directory.CreateTempSubdirectory("fork-startup-");
        try { action(Path.Combine(parent.FullName, "data"), Path.Combine(parent.FullName, "temp")); }
        finally { parent.Delete(true); }
    }

    [TestMethod]
    public void FreshLayoutCreatesManagedDirectories()
    {
        InTemp((data, temp) =>
        {
            StartupStoragePolicy.PrepareStorage(data, temp);
            Assert.IsTrue(Directory.Exists(Path.Combine(data, "Library", "wallpapers")));
            Assert.IsTrue(Directory.Exists(Path.Combine(data, "Library", "SaveData", "wpdata")));
            Assert.IsTrue(Directory.Exists(Path.Combine(temp, "CEF")));
        });
    }

    [TestMethod]
    public void RepeatedPreparationPreservesExistingDataAndCache()
    {
        InTemp((data, temp) =>
        {
            StartupStoragePolicy.PrepareStorage(data, temp);
            foreach (var file in new[] { Path.Combine(data, "Settings.json"), Path.Combine(data, "Library", "SaveData", "wpdata", "marker"), Path.Combine(temp, "CEF", "marker") })
                File.WriteAllText(file, "preserved");
            StartupStoragePolicy.PrepareStorage(data, temp);
            Assert.AreEqual("preserved", File.ReadAllText(Path.Combine(data, "Settings.json")));
            Assert.AreEqual("preserved", File.ReadAllText(Path.Combine(data, "Library", "SaveData", "wpdata", "marker")));
            Assert.AreEqual("preserved", File.ReadAllText(Path.Combine(temp, "CEF", "marker")));
        });
    }

    [TestMethod]
    public void DirectoryCollisionRejectedBeforeCreatingOtherPaths()
    {
        InTemp((data, temp) =>
        {
            Directory.CreateDirectory(data);
            File.WriteAllText(Path.Combine(data, "Mpv"), "preserved");
            Assert.ThrowsExactly<InvalidDataException>(() => StartupStoragePolicy.PrepareStorage(data, temp));
            Assert.IsFalse(Directory.Exists(Path.Combine(data, "logs")));
            Assert.IsFalse(Directory.Exists(temp));
        });
    }

    [TestMethod]
    public void RedirectedLibraryRejectedBeforeCreation()
    {
        InTemp((data, temp) =>
        {
            Directory.CreateDirectory(data);
            var outside = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(data)!, "outside"));
            var link = Path.Combine(data, "Library");
            Directory.CreateSymbolicLink(link, outside.FullName);
            try
            {
                Assert.ThrowsExactly<InvalidDataException>(() => StartupStoragePolicy.PrepareStorage(data, temp));
                Assert.AreEqual(0, Directory.GetFileSystemEntries(outside.FullName).Length);
                Assert.IsFalse(Directory.Exists(temp));
            }
            finally { Directory.Delete(link); }
        });
    }

    [TestMethod]
    public void RedirectedSettingsRejectedBeforeCreation()
    {
        InTemp((data, temp) =>
        {
            Directory.CreateDirectory(data);
            var target = Path.Combine(Path.GetDirectoryName(data)!, "target.json");
            File.WriteAllText(target, "{}");
            var link = Path.Combine(data, "Settings.json");
            File.CreateSymbolicLink(link, target);
            try
            {
                Assert.ThrowsExactly<InvalidDataException>(() => StartupStoragePolicy.PrepareStorage(data, temp));
                Assert.IsFalse(Directory.Exists(temp));
                Assert.AreEqual("{}", File.ReadAllText(target));
            }
            finally { File.Delete(link); }
        });
    }

    [TestMethod]
    public void MissingDefaultsCopiedWithoutReplacingExisting()
    {
        InTemp((data, temp) =>
        {
            StartupStoragePolicy.PrepareStorage(data, temp);
            var source = Path.Combine(temp, "default.json");
            var folder = Path.Combine(data, "Mpv");
            File.WriteAllText(source, "original");
            StartupStoragePolicy.CopyMissingDefault(source, folder, "LivelyProperties.json");
            File.WriteAllText(source, "new");
            StartupStoragePolicy.CopyMissingDefault(source, folder, "LivelyProperties.json");
            Assert.AreEqual("original", File.ReadAllText(Path.Combine(folder, "LivelyProperties.json")));
        });
    }

    [TestMethod]
    public void DefaultCopyRejectsRedirectedTarget()
    {
        InTemp((data, temp) =>
        {
            StartupStoragePolicy.PrepareStorage(data, temp);
            var source = Path.Combine(temp, "default.json");
            var target = Path.Combine(temp, "marker.json");
            var folder = Path.Combine(data, "Mpv");
            var link = Path.Combine(folder, "LivelyProperties.json");
            File.WriteAllText(source, "new");
            File.WriteAllText(target, "preserved");
            File.CreateSymbolicLink(link, target);
            try
            {
                Assert.ThrowsExactly<InvalidDataException>(() => StartupStoragePolicy.CopyMissingDefault(source, folder, "LivelyProperties.json"));
                Assert.AreEqual("preserved", File.ReadAllText(target));
            }
            finally { File.Delete(link); }
        });
    }
}
