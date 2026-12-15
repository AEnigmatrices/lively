using System.Text;
using System.Text.Json;
using Lively.Common.Helpers.Storage;
using Lively.Models;
using Lively.Models.Enums;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using Legacy = Newtonsoft.Json.JsonConvert;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class ApplicationRulesJsonWriterTests
{
    private static string Text(byte[] bytes) => new UTF8Encoding(false, true).GetString(bytes);

    [TestMethod]
    public void GeneratedWriterPreservesExactSemanticShape()
    {
        List<ApplicationRulesModel> rules =
        [
            new("ไทย 日本語 😀 & <tag> \"quoted\"", AppRules.pause),
            new(@"C:\Synthetic Fixture\app.exe", AppRules.ignore),
            new("duplicate", AppRules.kill),
            new("duplicate", AppRules.pause),
            new(null, AppRules.ignore),
            new("", AppRules.kill)
        ];
        var bytes = ApplicationRulesJsonWriter.Serialize(rules);
        Assert.IsFalse(bytes.AsSpan().StartsWith(Encoding.UTF8.GetPreamble()));
        var legacy = JToken.Parse(Legacy.SerializeObject(rules));
        var generated = JToken.Parse(Text(bytes));
        Assert.IsTrue(JToken.DeepEquals(legacy, generated));
        Assert.AreEqual(JTokenType.Integer, generated[0]!["Rule"]!.Type);
        Assert.AreEqual(JTokenType.Null, generated[4]!["AppName"]!.Type);
    }

    [TestMethod]
    public void EmptyRulesRemainAnArray()
    {
        var bytes = ApplicationRulesJsonWriter.Serialize([]);
        Assert.AreEqual("[]", Text(bytes));
    }

    [TestMethod]
    public void UndefinedNumericEnumIsPreservedRatherThanNormalized()
    {
        var rules = new List<ApplicationRulesModel> { new("synthetic", (AppRules)123) };
        var bytes = ApplicationRulesJsonWriter.Serialize(rules);
        Assert.AreEqual(123, JArray.Parse(Text(bytes))[0]!["Rule"]!.Value<int>());
        Assert.AreEqual((AppRules)123, Legacy.DeserializeObject<List<ApplicationRulesModel>>(Text(bytes))![0].Rule);
    }

    [TestMethod]
    public void NullListEntryRetainsLegacyShape()
    {
        List<ApplicationRulesModel> rules = [new("synthetic", AppRules.pause), null!];
        var bytes = ApplicationRulesJsonWriter.Serialize(rules);
        Assert.IsTrue(JToken.DeepEquals(JToken.Parse(Legacy.SerializeObject(rules)), JToken.Parse(Text(bytes))));
    }

    [TestMethod]
    public void InvalidUtf16IsRejectedRatherThanSilentlyReplaced()
    {
        var rules = new List<ApplicationRulesModel> { new("invalid-" + (char)0xD800, AppRules.pause) };
        Assert.ThrowsExactly<EncoderFallbackException>(() => ApplicationRulesJsonWriter.Serialize(rules));
    }

    [TestMethod]
    public void NullDocumentIsRejected()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ApplicationRulesJsonWriter.Serialize(null!));
    }

    [TestMethod]
    public void LegacyReaderRemainsCompatibleWithHistoricalSyntaxAndEncoding()
    {
        var dir = Directory.CreateTempSubdirectory("lively-rules-serializer-");
        try
        {
            var path = Path.Combine(dir.FullName, "AppRules.json");
            File.WriteAllText(path, """[/* historical */{'appname':'ไทย','rule':'ignore',}, {'AppName':null,'Rule':2}]""", Encoding.Unicode);
            var original = File.ReadAllBytes(path);
            var rules = JsonStorage<List<ApplicationRulesModel>>.LoadData(path);
            Assert.AreEqual("ไทย", rules[0].AppName);
            Assert.AreEqual(AppRules.ignore, rules[0].Rule);
            Assert.AreEqual(AppRules.kill, rules[1].Rule);
            var bytes = ApplicationRulesJsonWriter.Serialize(rules);
            CollectionAssert.AreEqual(original, File.ReadAllBytes(path));

            var candidatePath = Path.Combine(dir.FullName, "candidate.json");
            File.WriteAllBytes(candidatePath, bytes);
            var restored = JsonStorage<List<ApplicationRulesModel>>.LoadData(candidatePath);
            CollectionAssert.AreEqual(rules.Select(x => x.AppName).ToArray(), restored.Select(x => x.AppName).ToArray());
            CollectionAssert.AreEqual(rules.Select(x => x.Rule).ToArray(), restored.Select(x => x.Rule).ToArray());
            using var modern = JsonDocument.Parse(bytes);
            Assert.AreEqual(JsonValueKind.Number, modern.RootElement[0].GetProperty("Rule").ValueKind);
            Assert.AreEqual(JsonValueKind.Null, modern.RootElement[1].GetProperty("AppName").ValueKind);
        }
        finally { dir.Delete(true); }
    }

    [TestMethod]
    public void GeneratedWriterDoesNotMutateCallerRules()
    {
        var rules = new List<ApplicationRulesModel> { new("original", AppRules.ignore) };
        var first = ApplicationRulesJsonWriter.Serialize(rules);
        Assert.AreEqual("original", rules[0].AppName);
        Assert.AreEqual(AppRules.ignore, rules[0].Rule);
        rules[0].AppName = "later";
        Assert.AreEqual("original", JArray.Parse(Text(first))[0]!["AppName"]!.Value<string>());
        Assert.AreEqual("later", JArray.Parse(Text(ApplicationRulesJsonWriter.Serialize(rules)))[0]!["AppName"]!.Value<string>());
    }
}
