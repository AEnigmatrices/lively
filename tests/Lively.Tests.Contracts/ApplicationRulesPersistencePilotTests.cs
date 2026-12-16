using System.Text;
using Lively.Common.Helpers.Storage;
using Lively.Models;
using Lively.Models.Enums;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class ApplicationRulesPersistencePilotTests
{
    private static void InTemp(Action<string> action)
    {
        var dir = Directory.CreateTempSubdirectory("lively-rules-pilot-");
        try { action(Path.Combine(dir.FullName, "AppRules.json")); }
        finally { dir.Delete(true); }
    }

    private static List<ApplicationRulesModel> Rules(string name) =>
        [new(name, AppRules.ignore), new(name, AppRules.pause), new(null, AppRules.kill)];

    private static void AssertGenerated(string path, List<ApplicationRulesModel> rules) =>
        CollectionAssert.AreEqual(ApplicationRulesJsonWriter.Serialize(rules), File.ReadAllBytes(path));

    [TestMethod]
    public void OwnerCreatesAndSavesUsingGeneratedWriter()
    {
        InTemp(path =>
        {
            var owner = new ApplicationRulesStore(path);
            Assert.IsNull(owner.Reload());
            AssertGenerated(path, []);
            Assert.IsFalse(File.Exists(path + ".bak"));
            var initial = File.ReadAllBytes(path);
            var rules = Rules("ไทย 日本語 <synthetic>");
            owner.Replace(rules);
            AssertGenerated(path, rules);
            CollectionAssert.AreEqual(initial, File.ReadAllBytes(path + ".bak"));
            var reopened = new ApplicationRulesStore(path);
            Assert.IsNull(reopened.Reload());
            CollectionAssert.AreEqual(rules.Select(x => x.AppName).ToArray(),
                reopened.GetSnapshot().Select(x => x.AppName).ToArray());
            CollectionAssert.AreEqual(rules.Select(x => x.Rule).ToArray(),
                reopened.GetSnapshot().Select(x => x.Rule).ToArray());
        });
    }

    [TestMethod]
    public void LegacyInputIsNotRewrittenUntilSaveAndBackupRetainsExactBytes()
    {
        InTemp(path =>
        {
            File.WriteAllText(path, """[/* historical */{'appname':'ไทย','rule':'ignore',}]""", Encoding.Unicode);
            var original = File.ReadAllBytes(path);
            var owner = new ApplicationRulesStore(path);
            Assert.IsNull(owner.Reload());
            Assert.AreEqual("ไทย", owner.GetSnapshot()[0].AppName);
            Assert.AreEqual(AppRules.ignore, owner.GetSnapshot()[0].Rule);
            CollectionAssert.AreEqual(original, File.ReadAllBytes(path));
            Assert.IsFalse(File.Exists(path + ".bak"));
            owner.SaveCurrent();
            AssertGenerated(path, owner.GetSnapshot());
            CollectionAssert.AreEqual(original, File.ReadAllBytes(path + ".bak"));
            var generated = File.ReadAllBytes(path);
            owner.Replace(Rules("next"));
            AssertGenerated(path, Rules("next"));
            CollectionAssert.AreEqual(generated, File.ReadAllBytes(path + ".bak"));
        });
    }

    [TestMethod]
    public void CorruptPrimaryRecoveryRetainsOriginalAndRestoresLegacyBackupExactly()
    {
        InTemp(path =>
        {
            File.WriteAllText(path, "!", Encoding.Unicode);
            File.WriteAllText(path + ".bak", """[{"AppName":"backup","Rule":"ignore"}]""", Encoding.Unicode);
            var damaged = File.ReadAllBytes(path);
            var backup = File.ReadAllBytes(path + ".bak");
            var owner = new ApplicationRulesStore(path);
            Assert.IsNotNull(owner.Reload());
            Assert.AreEqual("backup", owner.GetSnapshot()[0].AppName);
            CollectionAssert.AreEqual(backup, File.ReadAllBytes(path));
            var archive = Directory.GetFiles(Path.GetDirectoryName(path)!, "AppRules.json.corrupt-*").Single();
            CollectionAssert.AreEqual(damaged, File.ReadAllBytes(archive));
            owner.Replace(Rules("recovered"));
            AssertGenerated(path, Rules("recovered"));
            CollectionAssert.AreEqual(backup, File.ReadAllBytes(path + ".bak"));
            CollectionAssert.AreEqual(damaged, File.ReadAllBytes(archive));
        });
    }

    [TestMethod]
    public void MissingPrimaryRestoresGeneratedBackupWithoutReserializing()
    {
        InTemp(path =>
        {
            var previous = Rules("previous");
            var bytes = ApplicationRulesJsonWriter.Serialize(previous);
            File.WriteAllBytes(path + ".bak", bytes);
            var owner = new ApplicationRulesStore(path);
            Assert.IsNotNull(owner.Reload());
            CollectionAssert.AreEqual(bytes, File.ReadAllBytes(path));
            CollectionAssert.AreEqual(bytes, File.ReadAllBytes(path + ".bak"));
            owner.Replace(Rules("new"));
            AssertGenerated(path, Rules("new"));
            CollectionAssert.AreEqual(bytes, File.ReadAllBytes(path + ".bak"));
        });
    }

    [TestMethod]
    public void WriterRejectionDoesNotRotateBackupOrPublishCandidate()
    {
        InTemp(path =>
        {
            var owner = new ApplicationRulesStore(path);
            owner.Reload();
            owner.Replace(Rules("original"));
            var primary = File.ReadAllBytes(path);
            var backup = File.ReadAllBytes(path + ".bak");
            Assert.ThrowsExactly<EncoderFallbackException>(() =>
                owner.Replace(Rules("invalid-" + (char)0xD800)));
            CollectionAssert.AreEqual(primary, File.ReadAllBytes(path));
            CollectionAssert.AreEqual(backup, File.ReadAllBytes(path + ".bak"));
            Assert.AreEqual("original", owner.GetSnapshot()[0].AppName);
            owner.Replace(Rules("retry"));
            AssertGenerated(path, Rules("retry"));
        });
    }

    [TestMethod]
    public void ExternalChangeStillRevokesSaveAdmissionUntilReload()
    {
        InTemp(path =>
        {
            var owner = new ApplicationRulesStore(path);
            owner.Reload();
            owner.Replace(Rules("original"));
            var backup = File.ReadAllBytes(path + ".bak");
            File.WriteAllText(path, """[{"AppName":"external","Rule":2}]""");
            var external = File.ReadAllBytes(path);
            Assert.ThrowsExactly<InvalidDataException>(() => owner.Replace(Rules("candidate")));
            Assert.ThrowsExactly<InvalidOperationException>(() => owner.SaveCurrent());
            CollectionAssert.AreEqual(external, File.ReadAllBytes(path));
            CollectionAssert.AreEqual(backup, File.ReadAllBytes(path + ".bak"));
            Assert.AreEqual("original", owner.GetSnapshot()[0].AppName);
            owner.Reload();
            Assert.AreEqual("external", owner.GetSnapshot()[0].AppName);
            owner.SaveCurrent();
            AssertGenerated(path, owner.GetSnapshot());
            CollectionAssert.AreEqual(external, File.ReadAllBytes(path + ".bak"));
        });
    }

    [TestMethod]
    public void GenericProtectedStorageStillUsesLegacyWriterEvenForRuleType()
    {
        InTemp(path =>
        {
            var rules = Rules("ไทย 日本語 <synthetic>");
            var expected = path + ".expected";
            JsonStorage<List<ApplicationRulesModel>>.StoreData(expected, rules);
            var generic = new ProtectedJsonStorage<List<ApplicationRulesModel>>(path);
            generic.LoadOrCreate(() => rules);
            CollectionAssert.AreEqual(File.ReadAllBytes(expected), File.ReadAllBytes(path));
            generic.Save(rules);
            CollectionAssert.AreEqual(File.ReadAllBytes(expected), File.ReadAllBytes(path));
            Assert.IsFalse(File.ReadAllBytes(path).AsSpan().SequenceEqual(ApplicationRulesJsonWriter.Serialize(rules)));
        });
    }
}
