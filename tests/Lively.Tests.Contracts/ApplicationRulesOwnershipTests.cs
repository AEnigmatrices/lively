using Lively.Common.Helpers.Storage;
using Lively.Models;
using Lively.Models.Enums;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class ApplicationRulesOwnershipTests
{
    private static void InTemp(Action<string> action)
    {
        var directory = Directory.CreateTempSubdirectory("lively-rules-ownership-");
        try { action(Path.Combine(directory.FullName, "AppRules.json")); }
        finally { directory.Delete(recursive: true); }
    }

    private static List<ApplicationRulesModel> Rules(string name) =>
        [new(name, AppRules.pause), new(name + "-second", AppRules.ignore)];

    [TestMethod]
    public void ReplacementPersistsInOrderBeforePublishing()
    {
        InTemp(path =>
        {
            var owner = new ApplicationRulesStore(path);
            owner.Reload();
            owner.Replace(Rules("one"));
            var disk = JsonStorage<List<ApplicationRulesModel>>.LoadData(path);
            CollectionAssert.AreEqual(new[] { "one", "one-second" }, disk.Select(x => x.AppName).ToArray());
            CollectionAssert.AreEqual(disk.Select(x => x.AppName).ToArray(), owner.GetSnapshot().Select(x => x.AppName).ToArray());
            Assert.AreEqual(AppRules.pause, owner.GetSnapshot()[0].Rule);
            Assert.AreEqual(AppRules.ignore, owner.GetSnapshot()[1].Rule);
        });
    }

    [TestMethod]
    public void InputAndReaderModelsDoNotAliasOwnedState()
    {
        InTemp(path =>
        {
            var owner = new ApplicationRulesStore(path);
            owner.Reload();
            var input = Rules("owned");
            owner.Replace(input);
            input[0].AppName = "changed-input";
            input.Clear();
            var snapshot = owner.GetSnapshot();
            snapshot[0].Rule = AppRules.kill;
            snapshot.Clear();
            Assert.AreEqual("owned", owner.GetSnapshot()[0].AppName);
            Assert.AreEqual(AppRules.pause, owner.GetSnapshot()[0].Rule);
            Assert.AreEqual(2, owner.GetSnapshot().Count);
        });
    }

    [TestMethod]
    public void ReaderSnapshotSurvivesReplacementWithoutPartialMutation()
    {
        InTemp(path =>
        {
            var owner = new ApplicationRulesStore(path);
            owner.Reload();
            owner.Replace(Rules("first"));
            var earlier = owner.GetSnapshot();
            owner.Replace(Rules("second"));
            CollectionAssert.AreEqual(new[] { "first", "first-second" }, earlier.Select(x => x.AppName).ToArray());
            CollectionAssert.AreEqual(new[] { "second", "second-second" }, owner.GetSnapshot().Select(x => x.AppName).ToArray());
        });
    }

    [TestMethod]
    public void FailedPersistenceDoesNotPublishCandidate()
    {
        InTemp(path =>
        {
            var owner = new ApplicationRulesStore(path);
            owner.Reload();
            owner.Replace(Rules("original"));
            var before = File.ReadAllBytes(path);
            using (var held = new FileStream(path + ".bak", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Assert.ThrowsExactly<IOException>(() => owner.Replace(Rules("candidate")));
            Assert.AreEqual("original", owner.GetSnapshot()[0].AppName);
            CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
        });
    }

    [TestMethod]
    public void FailedReloadRetainsLastSnapshotButBlocksReplacement()
    {
        InTemp(path =>
        {
            // Start with an existing valid primary and no backup.
            JsonStorage<List<ApplicationRulesModel>>.StoreData(path, Rules("original"));
            var owner = new ApplicationRulesStore(path);
            owner.Reload();
            File.WriteAllText(path, "!");
            Assert.ThrowsExactly<InvalidDataException>(() => owner.Reload());
            Assert.ThrowsExactly<InvalidOperationException>(() => owner.Replace(Rules("candidate")));
            Assert.AreEqual("original", owner.GetSnapshot()[0].AppName);
            Assert.AreEqual("!", File.ReadAllText(path));
        });
    }

    [TestMethod]
    public void ConcurrentReplacementsPublishWholeSnapshotsAndMatchDisk()
    {
        InTemp(path =>
        {
            var owner = new ApplicationRulesStore(path);
            owner.Reload();
            Parallel.For(0, 12, i =>
            {
                owner.Replace(Rules("rule-" + i));
                var snapshot = owner.GetSnapshot();
                Assert.AreEqual(2, snapshot.Count);
                Assert.AreEqual(snapshot[0].AppName + "-second", snapshot[1].AppName);
            });
            var final = owner.GetSnapshot();
            var disk = JsonStorage<List<ApplicationRulesModel>>.LoadData(path);
            CollectionAssert.AreEqual(final.Select(x => x.AppName).ToArray(), disk.Select(x => x.AppName).ToArray());
        });
    }
}
