using System.Text;
using Lively.Common.Helpers;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class AtomicPropertyCopyTests
{
    private static void InTemp(Action<string> action)
    {
        var directory = Directory.CreateTempSubdirectory("lively-property-copy-");
        try { action(directory.FullName); }
        finally { directory.Delete(recursive: true); }
    }

    private static string DefaultFile(string directory)
    {
        var path = Path.Combine(directory, "default.json");
        File.WriteAllText(path, """{"unknown":"ไทย","optional":null}""", Encoding.Unicode);
        return path;
    }

    [TestMethod]
    public void FirstCopyCreatesParentAndPreservesExactDefaultBytes()
    {
        InTemp(directory =>
        {
            var source = DefaultFile(directory);
            var target = Path.Combine(directory, "custom", "LivelyProperties.json");
            var original = File.ReadAllBytes(source);
            LivelyPropertyUtil.EnsureControlCopy(source, target);
            CollectionAssert.AreEqual(original, File.ReadAllBytes(target));
            CollectionAssert.AreEqual(original, File.ReadAllBytes(source));
            CollectionAssert.AreEqual(new[] { target }, Directory.GetFileSystemEntries(Path.GetDirectoryName(target)!));
        });
    }

    [TestMethod]
    public void ExistingCustomizationIsRetainedEvenWhenDefaultIsMissing()
    {
        InTemp(directory =>
        {
            var target = Path.Combine(directory, "LivelyProperties.json");
            File.WriteAllText(target, "customized");
            LivelyPropertyUtil.EnsureControlCopy(Path.Combine(directory, "missing.json"), target);
            Assert.AreEqual("customized", File.ReadAllText(target));
            CollectionAssert.AreEqual(new[] { target }, Directory.GetFileSystemEntries(directory));
        });
    }

    [TestMethod]
    public void ExplicitResetReplacesOnlyCustomizationWithExactBytes()
    {
        InTemp(directory =>
        {
            var source = DefaultFile(directory);
            var target = Path.Combine(directory, "LivelyProperties.json");
            File.WriteAllText(target, new string('x', 10000));
            var original = File.ReadAllBytes(source);
            LivelyPropertyUtil.RestoreDefaultControls(source, target);
            CollectionAssert.AreEqual(original, File.ReadAllBytes(target));
            CollectionAssert.AreEqual(original, File.ReadAllBytes(source));
            Assert.AreEqual(2, Directory.GetFileSystemEntries(directory).Length);
        });
    }

    [TestMethod]
    public void LockedSourceDoesNotChangeExistingCustomization()
    {
        InTemp(directory =>
        {
            var source = DefaultFile(directory);
            var target = Path.Combine(directory, "LivelyProperties.json");
            File.WriteAllText(target, "customized");
            using (var held = new FileStream(source, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Assert.ThrowsExactly<IOException>(() => LivelyPropertyUtil.RestoreDefaultControls(source, target));
            Assert.AreEqual("customized", File.ReadAllText(target));
            Assert.AreEqual(2, Directory.GetFileSystemEntries(directory).Length);
        });
    }

    [TestMethod]
    public void LockedTargetDoesNotChangeDefaultOrCustomization()
    {
        InTemp(directory =>
        {
            var source = DefaultFile(directory);
            var original = File.ReadAllBytes(source);
            var target = Path.Combine(directory, "LivelyProperties.json");
            File.WriteAllText(target, "customized");
            using (var held = new FileStream(target, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Assert.ThrowsExactly<IOException>(() => LivelyPropertyUtil.RestoreDefaultControls(source, target));
            Assert.AreEqual("customized", File.ReadAllText(target));
            CollectionAssert.AreEqual(original, File.ReadAllBytes(source));
            Assert.AreEqual(2, Directory.GetFileSystemEntries(directory).Length);
        });
    }

    [TestMethod]
    public void MissingDefaultDoesNotCreateCustomizationDirectory()
    {
        InTemp(directory =>
        {
            var target = Path.Combine(directory, "custom", "LivelyProperties.json");
            Assert.ThrowsExactly<FileNotFoundException>(() =>
                LivelyPropertyUtil.EnsureControlCopy(Path.Combine(directory, "missing.json"), target));
            Assert.IsFalse(Directory.Exists(Path.GetDirectoryName(target)));
        });
    }

    [TestMethod]
    public void RedirectedParentRejectedBeforeCreatingOutsideDirectory()
    {
        InTemp(directory =>
        {
            var source = DefaultFile(directory);
            var outside = Directory.CreateDirectory(Path.Combine(directory, "outside")).FullName;
            var link = Path.Combine(directory, "link");
            Directory.CreateSymbolicLink(link, outside);
            try
            {
                Assert.ThrowsExactly<InvalidDataException>(() =>
                    LivelyPropertyUtil.EnsureControlCopy(source, Path.Combine(link, "custom", "LivelyProperties.json")));
                Assert.AreEqual(0, Directory.GetFileSystemEntries(outside).Length);
            }
            finally { Directory.Delete(link); }
        });
    }

    [TestMethod]
    public void RedirectedExistingCustomizationRejectedRatherThanAccepted()
    {
        InTemp(directory =>
        {
            var source = DefaultFile(directory);
            var target = Path.Combine(directory, "LivelyProperties.json");
            var original = File.ReadAllBytes(source);
            File.CreateSymbolicLink(target, source);
            try
            {
                Assert.ThrowsExactly<InvalidDataException>(() => LivelyPropertyUtil.EnsureControlCopy(source, target));
                Assert.ThrowsExactly<InvalidDataException>(() => LivelyPropertyUtil.RestoreDefaultControls(source, target));
                CollectionAssert.AreEqual(original, File.ReadAllBytes(source));
            }
            finally { File.Delete(target); }
        });
    }

    [TestMethod]
    public void RedirectedDefaultAndSamePathResetAreRejected()
    {
        InTemp(directory =>
        {
            var source = DefaultFile(directory);
            var target = Path.Combine(directory, "LivelyProperties.json");
            var link = Path.Combine(directory, "link.json");
            var original = File.ReadAllBytes(source);
            File.CreateSymbolicLink(link, source);
            try
            {
                Assert.ThrowsExactly<InvalidDataException>(() => LivelyPropertyUtil.EnsureControlCopy(link, target));
                Assert.ThrowsExactly<InvalidDataException>(() => LivelyPropertyUtil.RestoreDefaultControls(source, source));
                Assert.IsFalse(File.Exists(target));
                CollectionAssert.AreEqual(original, File.ReadAllBytes(source));
            }
            finally { File.Delete(link); }
        });
    }
}
