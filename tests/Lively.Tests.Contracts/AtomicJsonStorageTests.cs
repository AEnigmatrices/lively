using Lively.Common.Helpers.Storage;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class AtomicJsonStorageTests
{
    private static void InTemp(Action<string> action)
    {
        var directory = Directory.CreateTempSubdirectory("lively-atomic-json-");
        try { action(directory.FullName); }
        finally { directory.Delete(recursive: true); }
    }

    private sealed class Sample
    {
        public string? Name { get; set; }
    }

    private sealed class FailingSample
    {
        public string Name => "new";
        public string Broken => throw new InvalidOperationException("Synthetic serialization failure.");
    }

    private static void AssertOnlyTarget(string path)
    {
        CollectionAssert.AreEqual(new[] { path }, Directory.GetFileSystemEntries(Path.GetDirectoryName(path)!));
    }

    [TestMethod]
    public void FirstPublicationCreatesOnlyCompleteDestination()
    {
        InTemp(directory =>
        {
            var path = Path.Combine(directory, "sample.json");
            JsonStorage<Sample>.StoreData(path, new Sample { Name = "ไทย 日本語" });
            Assert.AreEqual("ไทย 日本語", JsonStorage<Sample>.LoadData(path).Name);
            AssertOnlyTarget(path);
        });
    }

    [TestMethod]
    public void ReplacementPublishesCompleteNewDocumentWithoutTrailingOldBytes()
    {
        InTemp(directory =>
        {
            var path = Path.Combine(directory, "sample.json");
            JsonStorage<Sample>.StoreData(path, new Sample { Name = new string('x', 10000) });
            JsonStorage<Sample>.StoreData(path, new Sample { Name = "new" });
            Assert.AreEqual("new", JsonStorage<Sample>.LoadData(path).Name);
            Assert.IsFalse(File.ReadAllText(path).Contains("xxxx"));
            AssertOnlyTarget(path);
        });
    }

    [TestMethod]
    public void SerializationFailurePreservesExactOriginalBytes()
    {
        InTemp(directory =>
        {
            var path = Path.Combine(directory, "sample.json");
            File.WriteAllText(path, """{"Name":"original"}""");
            var before = File.ReadAllBytes(path);
            Assert.ThrowsExactly<JsonSerializationException>(() =>
                JsonStorage<FailingSample>.StoreData(path, new FailingSample()));
            CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
            AssertOnlyTarget(path);
        });
    }

    [TestMethod]
    public void SerializationFailureForMissingTargetDoesNotPublishPartialFile()
    {
        InTemp(directory =>
        {
            var path = Path.Combine(directory, "sample.json");
            Assert.ThrowsExactly<JsonSerializationException>(() =>
                JsonStorage<FailingSample>.StoreData(path, new FailingSample()));
            Assert.IsFalse(File.Exists(path));
            Assert.AreEqual(0, Directory.GetFileSystemEntries(directory).Length);
        });
    }

    [TestMethod]
    public void LockedDestinationRejectsCommitAndPreservesOriginal()
    {
        InTemp(directory =>
        {
            var path = Path.Combine(directory, "sample.json");
            File.WriteAllText(path, """{"Name":"original"}""");
            var before = File.ReadAllBytes(path);
            using (var held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Assert.ThrowsExactly<IOException>(() =>
                    JsonStorage<Sample>.StoreData(path, new Sample { Name = "new" }));
            CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
            AssertOnlyTarget(path);
        });
    }

    [TestMethod]
    public void ReadOnlyTargetIsNotReplaced()
    {
        InTemp(directory =>
        {
            var path = Path.Combine(directory, "sample.json");
            File.WriteAllText(path, """{"Name":"original"}""");
            var before = File.ReadAllBytes(path);
            File.SetAttributes(path, FileAttributes.ReadOnly);
            try
            {
                Assert.ThrowsExactly<UnauthorizedAccessException>(() =>
                    JsonStorage<Sample>.StoreData(path, new Sample { Name = "new" }));
                CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
                AssertOnlyTarget(path);
            }
            finally { File.SetAttributes(path, FileAttributes.Normal); }
        });
    }

    [TestMethod]
    public void RedirectedTargetIsRejectedWithoutChangingExternalFile()
    {
        InTemp(directory =>
        {
            var external = Path.Combine(directory, "external.json");
            var path = Path.Combine(directory, "sample.json");
            File.WriteAllText(external, """{"Name":"original"}""");
            File.CreateSymbolicLink(path, external);
            try
            {
                Assert.ThrowsExactly<InvalidDataException>(() =>
                    JsonStorage<Sample>.StoreData(path, new Sample { Name = "new" }));
                Assert.AreEqual("""{"Name":"original"}""", File.ReadAllText(external));
                Assert.AreEqual(2, Directory.GetFileSystemEntries(directory).Length);
            }
            finally { File.Delete(path); }
        });
    }

    [TestMethod]
    public void RedirectedParentIsRejectedBeforeCreatingStage()
    {
        InTemp(directory =>
        {
            var outside = Directory.CreateDirectory(Path.Combine(directory, "outside")).FullName;
            var link = Path.Combine(directory, "link");
            Directory.CreateSymbolicLink(link, outside);
            try
            {
                Assert.ThrowsExactly<InvalidDataException>(() =>
                    JsonStorage<Sample>.StoreData(Path.Combine(link, "sample.json"), new Sample()));
                Assert.AreEqual(0, Directory.GetFileSystemEntries(outside).Length);
            }
            finally { Directory.Delete(link); }
        });
    }

    [TestMethod]
    public void UnrelatedPendingFileIsNeverRemoved()
    {
        InTemp(directory =>
        {
            var other = Path.Combine(directory, "unrelated.json-pending");
            File.WriteAllText(other, "retained");
            var path = Path.Combine(directory, "sample.json");
            Assert.ThrowsExactly<JsonSerializationException>(() =>
                JsonStorage<FailingSample>.StoreData(path, new FailingSample()));
            Assert.AreEqual("retained", File.ReadAllText(other));
            CollectionAssert.AreEqual(new[] { other }, Directory.GetFileSystemEntries(directory));
        });
    }
}
