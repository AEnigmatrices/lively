using Lively.Common.Helpers.Archive;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class ManagedWallpaperStorageTests
{
    private static void InTemp(Action<string> action)
    {
        var parent = Directory.CreateTempSubdirectory("managed-wallpaper-");
        try { action(parent.FullName); }
        finally { parent.Delete(true); }
    }

    [TestMethod]
    public void LinkedEntryAllocationCreatesDistinctEmptyDirectories()
    {
        InTemp(root =>
        {
            var first = ManagedWallpaperStorage.AllocateLinkedEntry(root);
            File.WriteAllText(Path.Combine(first, "marker.txt"), "preserved");
            var second = ManagedWallpaperStorage.AllocateLinkedEntry(root);
            Assert.AreNotEqual(first, second);
            Assert.AreEqual(Path.Combine(root, "SaveData", "wptmp"), Path.GetDirectoryName(second));
            Assert.AreEqual(0, Directory.GetFileSystemEntries(second).Length);
            Assert.AreEqual("preserved", File.ReadAllText(Path.Combine(first, "marker.txt")));
        });
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void RemovalRetainsContentAndCustomization(bool installed)
    {
        InTemp(root =>
        {
            var entry = installed
                ? Directory.CreateDirectory(Path.Combine(root, "wallpapers", "entry")).FullName
                : ManagedWallpaperStorage.AllocateLinkedEntry(root);
            var properties = Directory.CreateDirectory(Path.Combine(root, "SaveData", "wpdata", Path.GetFileName(entry))).FullName;
            File.WriteAllText(Path.Combine(entry, "content.txt"), "content");
            File.WriteAllText(Path.Combine(properties, "property.json"), "customization");
            var retained = ManagedWallpaperStorage.RetireEntry(root, entry);
            Assert.IsFalse(Directory.Exists(entry));
            Assert.AreEqual(Path.GetFileName(entry), Path.GetFileName(retained));
            Assert.IsTrue(retained.StartsWith(Path.Combine(root, "SaveData", "removed") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
            Assert.AreEqual("content", File.ReadAllText(Path.Combine(retained, "content.txt")));
            Assert.AreEqual("customization", File.ReadAllText(Path.Combine(properties, "property.json")));
        });
    }

    [TestMethod]
    public void OutsideAndNestedEntriesAreRejected()
    {
        InTemp(root =>
        {
            var outside = Directory.CreateDirectory(Path.Combine(root, "outside")).FullName;
            var nested = Directory.CreateDirectory(Path.Combine(root, "wallpapers", "entry", "nested")).FullName;
            Assert.ThrowsExactly<InvalidDataException>(() => ManagedWallpaperStorage.RetireEntry(root, outside));
            Assert.ThrowsExactly<InvalidDataException>(() => ManagedWallpaperStorage.RetireEntry(root, nested));
            Assert.IsTrue(Directory.Exists(outside));
            Assert.IsTrue(Directory.Exists(nested));
            Assert.IsFalse(Directory.Exists(Path.Combine(root, "SaveData", "removed")));
        });
    }

    [TestMethod]
    public void RedirectedEntryIsNotMoved()
    {
        InTemp(root =>
        {
            var external = Directory.CreateDirectory(Path.Combine(root, "external")).FullName;
            var parent = Directory.CreateDirectory(Path.Combine(root, "wallpapers")).FullName;
            File.WriteAllText(Path.Combine(external, "marker.txt"), "preserved");
            var link = Path.Combine(parent, "entry");
            Directory.CreateSymbolicLink(link, external);
            try
            {
                Assert.ThrowsExactly<InvalidDataException>(() => ManagedWallpaperStorage.RetireEntry(root, link));
                Assert.AreEqual("preserved", File.ReadAllText(Path.Combine(external, "marker.txt")));
                Assert.IsTrue(Directory.Exists(link));
            }
            finally { Directory.Delete(link); }
        });
    }

    [TestMethod]
    public void RedirectedRecoveryDirectoryIsRejected()
    {
        InTemp(root =>
        {
            var entry = ManagedWallpaperStorage.AllocateLinkedEntry(root);
            var target = Directory.CreateDirectory(Path.Combine(root, "external")).FullName;
            var link = Path.Combine(root, "SaveData", "removed");
            Directory.CreateSymbolicLink(link, target);
            try
            {
                Assert.ThrowsExactly<InvalidDataException>(() => ManagedWallpaperStorage.RetireEntry(root, entry));
                Assert.IsTrue(Directory.Exists(entry));
                Assert.AreEqual(0, Directory.GetFileSystemEntries(target).Length);
            }
            finally { Directory.Delete(link); }
        });
    }

    [TestMethod]
    public void RedirectedAllocationParentIsRejected()
    {
        InTemp(root =>
        {
            var target = Directory.CreateDirectory(Path.Combine(root, "external")).FullName;
            var parent = Directory.CreateDirectory(Path.Combine(root, "SaveData")).FullName;
            var link = Path.Combine(parent, "wptmp");
            Directory.CreateSymbolicLink(link, target);
            try
            {
                Assert.ThrowsExactly<InvalidDataException>(() => ManagedWallpaperStorage.AllocateLinkedEntry(root));
                Assert.AreEqual(0, Directory.GetFileSystemEntries(target).Length);
            }
            finally { Directory.Delete(link); }
        });
    }
}
