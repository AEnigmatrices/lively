using Lively.Common.Helpers.Storage;
using Lively.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Drawing;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class WallpaperLayoutOwnershipTests
{
    private static void InTemp(Action<string> action)
    {
        var directory = Directory.CreateTempSubdirectory("lively-layout-ownership-");
        try { action(Path.Combine(directory.FullName, "WallpaperLayout.json")); }
        finally { directory.Delete(recursive: true); }
    }

    private static List<WallpaperLayoutModel> Layout(string name) =>
        [new(new DisplayMonitor
        {
            DeviceId = name, DeviceName = "device", DisplayName = "display",
            HMonitor = new IntPtr(42), Index = 3, IsPrimary = true,
            Bounds = new Rectangle(1, 2, 1920, 1080),
            WorkingArea = new Rectangle(1, 2, 1920, 1040), isStale = true
        }, name + "-path"), new(new DisplayMonitor { DeviceId = name + "-disconnected" }, name + "-second")];

    [TestMethod]
    public void ReplacementRetainsOrderAndLegacyMonitorValues()
    {
        InTemp(path =>
        {
            var owner = new WallpaperLayoutStore(path);
            owner.Reload();
            owner.Replace(Layout("first"));
            var disk = JsonStorage<List<WallpaperLayoutModel>>.LoadData(path);
            var snapshot = owner.GetSnapshot();
            CollectionAssert.AreEqual(new[] { "first-path", "first-second" }, disk.Select(x => x.LivelyInfoPath).ToArray());
            CollectionAssert.AreEqual(disk.Select(x => x.LivelyInfoPath).ToArray(), snapshot.Select(x => x.LivelyInfoPath).ToArray());
            Assert.AreEqual("first", disk[0].Display.DeviceId);
            Assert.AreEqual("device", disk[0].Display.DeviceName);
            Assert.AreEqual("display", disk[0].Display.DisplayName);
            Assert.AreEqual(new IntPtr(42), disk[0].Display.HMonitor);
            Assert.AreEqual(3, disk[0].Display.Index);
            Assert.IsTrue(disk[0].Display.IsPrimary);
            Assert.IsTrue(disk[0].Display.isStale);
            Assert.AreEqual(new Rectangle(1, 2, 1920, 1080), disk[0].Display.Bounds);
            Assert.AreEqual(new Rectangle(1, 2, 1920, 1040), disk[0].Display.WorkingArea);
            StringAssert.Contains(File.ReadAllText(path), "\"LivelyScreen\"");
            Assert.AreEqual("first-disconnected", snapshot[1].Display.DeviceId);
        });
    }

    [TestMethod]
    public void InputsAndReadersCannotMutateOwnedEntriesOrMonitors()
    {
        InTemp(path =>
        {
            var owner = new WallpaperLayoutStore(path);
            owner.Reload();
            var input = Layout("original");
            owner.Replace(input);
            input[0].Display.DeviceId = "changed";
            input[0].LivelyInfoPath = "changed";
            input.Clear();
            var snapshot = owner.GetSnapshot();
            snapshot[0].Display.Bounds = Rectangle.Empty;
            snapshot[0].LivelyInfoPath = "changed again";
            snapshot.Clear();
            var current = owner.GetSnapshot();
            Assert.AreEqual(2, current.Count);
            Assert.AreEqual("original", current[0].Display.DeviceId);
            Assert.AreEqual("original-path", current[0].LivelyInfoPath);
            Assert.AreEqual(new Rectangle(1, 2, 1920, 1080), current[0].Display.Bounds);
        });
    }

    [TestMethod]
    public void FailedPersistenceRetainsPreviousLayout()
    {
        InTemp(path =>
        {
            var owner = new WallpaperLayoutStore(path);
            owner.Reload();
            owner.Replace(Layout("original"));
            var bytes = File.ReadAllBytes(path);
            using (var held = new FileStream(path + ".bak", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Assert.ThrowsExactly<IOException>(() => owner.Replace(Layout("candidate")));
            Assert.AreEqual("original-path", owner.GetSnapshot()[0].LivelyInfoPath);
            CollectionAssert.AreEqual(bytes, File.ReadAllBytes(path));
        });
    }

    [TestMethod]
    public void FailedReloadPreservesSnapshotAndRevokesSaveAdmission()
    {
        InTemp(path =>
        {
            JsonStorage<List<WallpaperLayoutModel>>.StoreData(path, Layout("original"));
            var owner = new WallpaperLayoutStore(path);
            owner.Reload();
            File.WriteAllText(path, "!");
            Assert.ThrowsExactly<InvalidDataException>(() => owner.Reload());
            Assert.ThrowsExactly<InvalidOperationException>(() => owner.Replace(Layout("candidate")));
            Assert.AreEqual("original-path", owner.GetSnapshot()[0].LivelyInfoPath);
            Assert.AreEqual("!", File.ReadAllText(path));
        });
    }

    [TestMethod]
    public void ConcurrentReplacementPublishesCompleteLayoutAndMatchesDisk()
    {
        InTemp(path =>
        {
            var owner = new WallpaperLayoutStore(path);
            owner.Reload();
            Parallel.For(0, 12, i =>
            {
                owner.Replace(Layout("layout-" + i));
                var snapshot = owner.GetSnapshot();
                Assert.AreEqual(2, snapshot.Count);
                Assert.AreEqual(snapshot[0].Display.DeviceId + "-disconnected", snapshot[1].Display.DeviceId);
            });
            var final = owner.GetSnapshot();
            var disk = JsonStorage<List<WallpaperLayoutModel>>.LoadData(path);
            CollectionAssert.AreEqual(final.Select(x => x.LivelyInfoPath).ToArray(), disk.Select(x => x.LivelyInfoPath).ToArray());
        });
    }

    [TestMethod]
    public void LegacyNullEntriesAndDisplaysRemainReadable()
    {
        InTemp(path =>
        {
            JsonStorage<List<WallpaperLayoutModel>>.StoreData(path, [null, new(null, "legacy")]);
            var owner = new WallpaperLayoutStore(path);
            owner.Reload();
            var earlier = owner.GetSnapshot();
            Assert.IsNull(earlier[0]);
            Assert.IsNull(earlier[1].Display);
            Assert.AreEqual("legacy", earlier[1].LivelyInfoPath);
            owner.Replace(Layout("new"));
            Assert.IsNull(earlier[0]);
            Assert.IsNull(earlier[1].Display);
            Assert.AreEqual("new-path", owner.GetSnapshot()[0].LivelyInfoPath);
        });
    }
}
