using Lively.Common.Helpers.Archive;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class MediaConversionWorkspaceTests
{
    private static async Task InTemp(Func<string, string, Task> test)
    {
        var parent = Directory.CreateTempSubdirectory("lively-conversion-");
        try
        {
            var source = Path.Combine(parent.FullName, "original.webp");
            File.WriteAllText(source, "source");
            await test(Path.Combine(parent.FullName, "temp"), source);
        }
        finally { parent.Delete(true); }
    }

    private static string Parent(string root) => Path.Combine(root, "media-conversion");
    private static void AssertEmpty(string root) =>
        Assert.IsTrue(!Directory.Exists(Parent(root)) || Directory.GetFileSystemEntries(Parent(root)).Length == 0);
    private static Task<bool> Convert(string source, string output)
    {
        Assert.AreEqual("source", File.ReadAllText(source));
        Assert.IsFalse(File.Exists(output));
        File.WriteAllText(output, "converted");
        return Task.FromResult(true);
    }
    private static void UnexpectedCleanup(Exception error) => Assert.Fail(error.ToString());

    [TestMethod]
    public async Task LocalConsumerReceivesFreshOutputAndCleanupFollowsUse()
    {
        await InTemp(async (root, source) =>
        {
            string? seen = null;
            var result = await MediaConversionWorkspace.RunAsync(root, source, ".webm", Convert, output =>
            {
                seen = output;
                Assert.AreEqual("original.webm", Path.GetFileName(output));
                Assert.AreEqual("converted", File.ReadAllText(output));
                return Task.FromResult("committed");
            }, false, UnexpectedCleanup);
            Assert.AreEqual("committed", result);
            Assert.IsNotNull(seen);
            Assert.IsFalse(File.Exists(seen));
            AssertEmpty(root);
            Assert.AreEqual("source", File.ReadAllText(source));
        });
    }

    [TestMethod]
    public async Task RepeatedHandoffsNeverOverwriteEarlierOutput()
    {
        await InTemp(async (root, source) =>
        {
            var first = await MediaConversionWorkspace.RunAsync(root, source, ".webm", Convert,
                output => Task.FromResult(output), true, UnexpectedCleanup);
            var second = await MediaConversionWorkspace.RunAsync(root, source, ".webm", Convert,
                output => Task.FromResult(output), true, UnexpectedCleanup);
            Assert.AreNotEqual(first, second);
            Assert.AreEqual("converted", File.ReadAllText(first));
            Assert.AreEqual("converted", File.ReadAllText(second));
            Assert.AreEqual(2, Directory.GetDirectories(Parent(root)).Length);
        });
    }

    [TestMethod]
    public async Task UnconfirmedCrossProcessHandoffRetainsOutput()
    {
        await InTemp(async (root, source) =>
        {
            string? seen = null;
            await Assert.ThrowsExactlyAsync<TimeoutException>(() =>
                MediaConversionWorkspace.RunAsync<string>(root, source, ".webm", Convert, output =>
                {
                    seen = output;
                    return Task.FromException<string>(new TimeoutException());
                }, true, UnexpectedCleanup));
            Assert.IsNotNull(seen);
            Assert.AreEqual("converted", File.ReadAllText(seen));
        });
    }

    [TestMethod]
    public async Task LocalConsumerFailureCleansOwnWorkspace()
    {
        await InTemp(async (root, source) =>
        {
            await Assert.ThrowsExactlyAsync<IOException>(() =>
                MediaConversionWorkspace.RunAsync<string>(root, source, ".webm", Convert,
                    _ => Task.FromException<string>(new IOException()), false, UnexpectedCleanup));
            AssertEmpty(root);
        });
    }

    [TestMethod]
    public async Task ConverterFailureDoesNotHandOffPartialOutput()
    {
        await InTemp(async (root, source) =>
        {
            var result = await MediaConversionWorkspace.RunAsync<string>(root, source, ".webm",
                (_, output) =>
                {
                    File.WriteAllText(output, "partial");
                    return Task.FromResult(false);
                }, _ => throw new InvalidOperationException("Must not hand off."), true, UnexpectedCleanup);
            Assert.IsNull(result);
            AssertEmpty(root);
        });
    }

    [TestMethod]
    public async Task EmptyOutputAndUnsupportedExtensionAreRejected()
    {
        await InTemp(async (root, source) =>
        {
            await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
                MediaConversionWorkspace.RunAsync<string>(root, source, ".webm",
                    (_, output) => { File.WriteAllText(output, ""); return Task.FromResult(true); },
                    _ => throw new InvalidOperationException("Must not hand off."), true, UnexpectedCleanup));
            AssertEmpty(root);
            await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
                MediaConversionWorkspace.RunAsync<string>(root, source, ".exe", Convert,
                    _ => throw new InvalidOperationException("Must not hand off."), true, UnexpectedCleanup));
            AssertEmpty(root);
        });
    }

    [TestMethod]
    public async Task CancellationBeforeHandoffCleansEvenWhenRetentionRequested()
    {
        await InTemp(async (root, source) =>
        {
            using var cancellation = new CancellationTokenSource();
            await Assert.ThrowsExactlyAsync<OperationCanceledException>(() =>
                MediaConversionWorkspace.RunAsync<string>(root, source, ".webm", async (input, output) =>
                {
                    var converted = await Convert(input, output);
                    cancellation.Cancel();
                    return converted;
                }, _ => throw new InvalidOperationException("Must not hand off."), true, UnexpectedCleanup, cancellation.Token));
            AssertEmpty(root);
        });
    }

    [TestMethod]
    public async Task RedirectedConversionParentIsRejected()
    {
        await InTemp(async (root, source) =>
        {
            Directory.CreateDirectory(root);
            var outside = Directory.CreateDirectory(Path.Combine(root, "outside")).FullName;
            Directory.CreateSymbolicLink(Parent(root), outside);
            try
            {
                await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
                    MediaConversionWorkspace.RunAsync<string>(root, source, ".webm", Convert,
                        _ => throw new InvalidOperationException("Must not hand off."), true, UnexpectedCleanup));
                Assert.AreEqual(0, Directory.GetFileSystemEntries(outside).Length);
            }
            finally { Directory.Delete(Parent(root)); }
        });
    }

    [TestMethod]
    public async Task CleanupFailureIsReportedWithoutDiscardingCommittedResult()
    {
        await InTemp(async (root, source) =>
        {
            string? workspace = null;
            Exception? observed = null;
            var outside = Directory.CreateDirectory(Path.Combine(root, "outside")).FullName;
            try
            {
                var result = await MediaConversionWorkspace.RunAsync(root, source, ".webm", Convert, output =>
                {
                    workspace = Path.GetDirectoryName(output)!;
                    Directory.CreateSymbolicLink(Path.Combine(workspace, "redirect"), outside);
                    return Task.FromResult("committed");
                }, false, error => observed = error);
                Assert.AreEqual("committed", result);
                Assert.IsInstanceOfType<InvalidDataException>(observed);
                Assert.AreEqual(0, Directory.GetFileSystemEntries(outside).Length);
            }
            finally
            {
                if (workspace != null)
                    Directory.Delete(Path.Combine(workspace, "redirect"));
            }
        });
    }
}
