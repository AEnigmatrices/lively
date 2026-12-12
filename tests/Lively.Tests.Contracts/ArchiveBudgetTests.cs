using System.IO.Compression;
using System.Text;
using Lively.Common;
using Lively.Common.Helpers.Archive;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class ArchiveBudgetTests
{
    private const string Content = "synthetic ordinary content";
    private static string MakeArchive(DirectoryInfo parent, params string[] names)
    {
        var path = Path.Combine(parent.FullName, "archive.zip");
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var name in names)
        {
            var entry = archive.CreateEntry(name, CompressionLevel.NoCompression);
            using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
            writer.Write(Content);
        }
        return path;
    }

    [TestMethod]
    [DataRow(1, 1024, 1024, 10)]
    [DataRow(4096, 1, 1024, 10)]
    [DataRow(4096, 1024, 40, 10)]
    [DataRow(4096, 1024, 1024, 1)]
    public void ArchiveLimitsRejectBeforeOutput(int input, int entry, int total, int count)
    {
        var parent = Directory.CreateTempSubdirectory("archive-budget-");
        try
        {
            var zip = MakeArchive(parent, "one.txt", "two.txt");
            var output = Path.Combine(parent.FullName, "output");
            var limits = new ArchiveExtractionLimits(input, entry, total, count);
            Assert.ThrowsExactly<InvalidDataException>(() => ZipExtract.ZipExtractFile(zip, output, false, limits));
            Assert.IsFalse(Directory.Exists(output));
        }
        finally { parent.Delete(true); }
    }

    [TestMethod]
    public void ExactExpandedLimitsPermitRegularArchive()
    {
        var parent = Directory.CreateTempSubdirectory("archive-exact-");
        try
        {
            var zip = MakeArchive(parent, "one.txt", "two.txt");
            var output = Path.Combine(parent.FullName, "output");
            var limits = new ArchiveExtractionLimits(new FileInfo(zip).Length, Content.Length, Content.Length * 2, 2);
            ZipExtract.ZipExtractFile(zip, output, false, limits);
            Assert.AreEqual(Content, File.ReadAllText(Path.Combine(output, "two.txt")));
        }
        finally { parent.Delete(true); }
    }

    [TestMethod]
    public void ExcessiveDepthRejectsBeforeOutput()
    {
        var parent = Directory.CreateTempSubdirectory("archive-depth-");
        try
        {
            var zip = MakeArchive(parent, string.Join("/", Enumerable.Repeat("d", 34)) + "/file.txt");
            var output = Path.Combine(parent.FullName, "output");
            Assert.ThrowsExactly<InvalidDataException>(() => ZipExtract.ZipExtractFile(zip, output, false));
            Assert.IsFalse(Directory.Exists(output));
        }
        finally { parent.Delete(true); }
    }

    [TestMethod]
    public void CancelledExtractionDoesNotCreateOutput()
    {
        var parent = Directory.CreateTempSubdirectory("archive-cancel-");
        try
        {
            var zip = MakeArchive(parent, "one.txt");
            var output = Path.Combine(parent.FullName, "output");
            using var cancel = new CancellationTokenSource();
            cancel.Cancel();
            Assert.ThrowsExactly<OperationCanceledException>(() =>
                ZipExtract.ZipExtractFile(zip, output, false, ArchiveExtractionLimits.Default, cancel.Token));
            Assert.IsFalse(Directory.Exists(output));
        }
        finally { parent.Delete(true); }
    }

    [TestMethod]
    public void CorruptStoredContentFailsIntegrityCheck()
    {
        var parent = Directory.CreateTempSubdirectory("archive-crc-");
        try
        {
            var zip = MakeArchive(parent, "one.txt");
            var bytes = File.ReadAllBytes(zip);
            int offset = bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(Content));
            Assert.IsTrue(offset >= 0, "Stored fixture content should be present.");
            bytes[offset] ^= 1;
            File.WriteAllBytes(zip, bytes);
            Assert.ThrowsExactly<InvalidDataException>(() =>
                ZipExtract.ZipExtractFile(zip, Path.Combine(parent.FullName, "output"), false));
        }
        finally { parent.Delete(true); }
    }

    [TestMethod]
    public void TruncatedEndRecordFailsProbeAndExtraction()
    {
        var parent = Directory.CreateTempSubdirectory("archive-truncated-");
        try
        {
            var zip = MakeArchive(parent, "LivelyInfo.json");
            Assert.IsTrue(FileTypes.IsWallpaperPackage(zip));
            using (var stream = File.OpenWrite(zip))
                stream.SetLength(stream.Length - 1);
            var output = Path.Combine(parent.FullName, "output");
            Assert.IsFalse(FileTypes.IsWallpaperPackage(zip));
            Assert.ThrowsExactly<InvalidDataException>(() => ZipExtract.ZipExtractFile(zip, output, true));
            Assert.IsFalse(Directory.Exists(output));
        }
        finally { parent.Delete(true); }
    }

    [TestMethod]
    public void NestedMetadataIsNotRecognizedAsWallpaperPackage()
    {
        var parent = Directory.CreateTempSubdirectory("archive-probe-");
        try
        {
            var zip = MakeArchive(parent, "nested/LivelyInfo.json");
            Assert.IsFalse(FileTypes.IsWallpaperPackage(zip));
        }
        finally { parent.Delete(true); }
    }

    [TestMethod]
    public void InvalidLimitsCannotRaisePolicyCeilings()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ArchiveExtractionLimits(0, 1, 1, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ArchiveExtractionLimits(1, 1, 1, 10001));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ArchiveExtractionLimits(long.MaxValue, 1, 1, 1));
    }
}
