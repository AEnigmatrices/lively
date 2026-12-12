using System.IO.Compression;
using Lively.Common.Helpers.Archive;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class ArchiveContainmentTests
{
    private static string MakeArchive(DirectoryInfo parent, params string[] names)
    {
        string path = Path.Combine(parent.FullName, "sample.zip");
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var name in names)
        {
            var entry = archive.CreateEntry(name);
            if (!name.EndsWith("/") && !name.EndsWith("\\"))
            {
                using var writer = new StreamWriter(entry.Open());
                writer.Write("synthetic");
            }
        }
        return path;
    }

    [TestMethod]
    public void RegularNestedArchiveExtracts()
    {
        var parent = Directory.CreateTempSubdirectory("archive-normal-");
        try
        {
            var zip = MakeArchive(parent, "LivelyInfo.json", "media/", "media/picture.txt");
            var root = Path.Combine(parent.FullName, "output");
            ZipExtract.ZipExtractFile(zip, root, true);
            Assert.AreEqual("synthetic", File.ReadAllText(Path.Combine(root, "media", "picture.txt")));
            Assert.IsTrue(File.Exists(Path.Combine(root, "LivelyInfo.json")));
        }
        finally { parent.Delete(true); }
    }

    [TestMethod]
    public void MissingRootMetadataRejectsBeforeWriting()
    {
        var parent = Directory.CreateTempSubdirectory("archive-metadata-");
        try
        {
            var zip = MakeArchive(parent, "nested/LivelyInfo.json");
            var root = Path.Combine(parent.FullName, "output");
            Assert.ThrowsExactly<InvalidDataException>(() => ZipExtract.ZipExtractFile(zip, root, true));
            Assert.IsFalse(Directory.Exists(root));
        }
        finally { parent.Delete(true); }
    }

    [TestMethod]
    [DataRow("../marker.txt")]
    [DataRow("nested/../marker.txt")]
    [DataRow("/marker.txt")]
    [DataRow("C:marker.txt")]
    [DataRow("folder\\..\\marker.txt")]
    [DataRow("folder//marker.txt")]
    [DataRow("marker.txt:stream")]
    [DataRow("folder./marker.txt")]
    [DataRow("NUL.txt")]
    [DataRow("folder /marker.txt")]
    public void InvalidNameRejectsBeforeAnyOutput(string name)
    {
        var parent = Directory.CreateTempSubdirectory("archive-name-");
        try
        {
            var marker = Path.Combine(parent.FullName, "marker.txt");
            File.WriteAllText(marker, "preserved");
            var zip = MakeArchive(parent, "ordinary.txt", name);
            var root = Path.Combine(parent.FullName, "output");
            Assert.ThrowsExactly<InvalidDataException>(() => ZipExtract.ZipExtractFile(zip, root, false));
            Assert.IsFalse(Directory.Exists(root));
            Assert.AreEqual("preserved", File.ReadAllText(marker));
        }
        finally { parent.Delete(true); }
    }

    [TestMethod]
    public void CaseInsensitiveDuplicateRejectsBeforeWriting()
    {
        var parent = Directory.CreateTempSubdirectory("archive-duplicate-");
        try
        {
            var zip = MakeArchive(parent, "sample.txt", "Sample.txt");
            var root = Path.Combine(parent.FullName, "output");
            Assert.ThrowsExactly<InvalidDataException>(() => ZipExtract.ZipExtractFile(zip, root, false));
            Assert.IsFalse(Directory.Exists(root));
        }
        finally { parent.Delete(true); }
    }

    [TestMethod]
    public void FileDirectoryConflictRejectsBeforeWriting()
    {
        var parent = Directory.CreateTempSubdirectory("archive-conflict-");
        try
        {
            var zip = MakeArchive(parent, "sample", "sample/child.txt");
            var root = Path.Combine(parent.FullName, "output");
            Assert.ThrowsExactly<InvalidDataException>(() => ZipExtract.ZipExtractFile(zip, root, false));
            Assert.IsFalse(Directory.Exists(root));
        }
        finally { parent.Delete(true); }
    }

    [TestMethod]
    public void ExistingFileIsNotOverwritten()
    {
        var parent = Directory.CreateTempSubdirectory("archive-existing-");
        try
        {
            var root = parent.CreateSubdirectory("output").FullName;
            var marker = Path.Combine(root, "marker.txt");
            File.WriteAllText(marker, "preserved");
            var zip = MakeArchive(parent, "ordinary.txt", "marker.txt");
            Assert.ThrowsExactly<InvalidDataException>(() => ZipExtract.ZipExtractFile(zip, root, false));
            Assert.AreEqual("preserved", File.ReadAllText(marker));
            Assert.IsFalse(File.Exists(Path.Combine(root, "ordinary.txt")));
        }
        finally { parent.Delete(true); }
    }

    [TestMethod]
    public void ArchiveReparseAncestorIsRejectedBeforeWriting()
    {
        var parent = Directory.CreateTempSubdirectory("archive-link-");
        try
        {
            var root = parent.CreateSubdirectory("output").FullName;
            var other = parent.CreateSubdirectory("other").FullName;
            var marker = Path.Combine(other, "marker.txt");
            File.WriteAllText(marker, "preserved");
            var link = Path.Combine(root, "redirected");
            Directory.CreateSymbolicLink(link, other);
            try
            {
                var zip = MakeArchive(parent, "ordinary.txt", "redirected/marker.txt");
                Assert.ThrowsExactly<InvalidDataException>(() => ZipExtract.ZipExtractFile(zip, root, false));
                Assert.AreEqual("preserved", File.ReadAllText(marker));
                Assert.IsFalse(File.Exists(Path.Combine(root, "ordinary.txt")));
            }
            finally { Directory.Delete(link); }
        }
        finally { parent.Delete(true); }
    }
}
