using Lively.Common.Factories;
using Lively.Common.Helpers.Archive;
using Lively.Common.Helpers.Storage;
using Lively.Models;
using Lively.Models.Enums;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class WallpaperMetadataSafetyTests
{
    private static void WithEntry(Action<string, LivelyInfoModel> action)
    {
        var parent = Directory.CreateTempSubdirectory("metadata-safety-");
        try
        {
            File.WriteAllText(Path.Combine(parent.FullName, "index.html"), "synthetic");
            action(parent.FullName, new LivelyInfoModel { Type = WallpaperType.web, FileName = "index.html" });
        }
        finally { parent.Delete(true); }
    }

    private static LibraryModel Load(string root, LivelyInfoModel metadata)
    {
        JsonStorage<LivelyInfoModel>.StoreData(Path.Combine(root, "LivelyInfo.json"), metadata);
        return new WallpaperLibraryFactory().CreateFromDirectory(root);
    }

    [TestMethod]
    [DataRow("../outside.html")]
    [DataRow("C:outside.html")]
    [DataRow("missing.html")]
    public void PortableMainFileRejectsInvalidReference(string reference)
    {
        WithEntry((root, metadata) =>
        {
            metadata.FileName = reference;
            Assert.ThrowsExactly<InvalidDataException>(() => Load(root, metadata));
        });
    }

    [TestMethod]
    public void PortableOptionalAssetCannotEscape()
    {
        WithEntry((root, metadata) =>
        {
            metadata.Thumbnail = "../outside.png";
            Assert.ThrowsExactly<InvalidDataException>(() => Load(root, metadata));
        });
    }

    [TestMethod]
    public void MissingOptionalAssetRetainsFallback()
    {
        WithEntry((root, metadata) =>
        {
            metadata.Preview = "missing.gif";
            Assert.IsNull(Load(root, metadata).PreviewClipPath);
        });
    }

    [TestMethod]
    public void InvalidOnlineSchemeRejectedEvenForExternalFlag()
    {
        WithEntry((root, metadata) =>
        {
            metadata.Type = WallpaperType.url;
            metadata.FileName = "file:///C:/synthetic.html";
            metadata.IsAbsolutePath = true;
            Assert.ThrowsExactly<InvalidDataException>(() => Load(root, metadata));
        });
    }

    [TestMethod]
    public void MetadataSizeLimitPrecedesParsing()
    {
        WithEntry((root, _) =>
        {
            File.WriteAllText(Path.Combine(root, "LivelyInfo.json"), new string(' ', 1024 * 1024 + 1));
            Assert.ThrowsExactly<InvalidDataException>(() => new WallpaperLibraryFactory().GetMetadata(root));
        });
    }

    [TestMethod]
    public void MetadataFileLinkRejected()
    {
        WithEntry((root, _) =>
        {
            var target = Path.Combine(root, "target.json");
            File.WriteAllText(target, "{}");
            var link = Path.Combine(root, "LivelyInfo.json");
            File.CreateSymbolicLink(link, target);
            try { Assert.ThrowsExactly<InvalidDataException>(() => new WallpaperLibraryFactory().GetMetadata(root)); }
            finally { File.Delete(link); }
        });
    }

    [TestMethod]
    public void LinkedPropertyFileRejected()
    {
        WithEntry((root, metadata) =>
        {
            var target = Path.Combine(root, "target.json");
            File.WriteAllText(target, "{}");
            var link = Path.Combine(root, "LivelyProperties.json");
            File.CreateSymbolicLink(link, target);
            try { Assert.ThrowsExactly<InvalidDataException>(() => Load(root, metadata)); }
            finally { File.Delete(link); }
        });
    }

    [TestMethod]
    public void ArbitraryMetadataDirectoryIsNotManaged()
    {
        WithEntry((root, _) =>
            Assert.ThrowsExactly<InvalidDataException>(() => WallpaperMetadataPolicy.RequireManagedEntry(root)));
    }
}
