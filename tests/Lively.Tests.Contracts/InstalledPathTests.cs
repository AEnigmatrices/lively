using Lively.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class InstalledPathTests
{
    [TestMethod]
    public void DefaultInstallationRootIsSeparateFromDataRoot()
    {
        Assert.AreEqual(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", ForkIdentity.Prefix),
            ForkIdentity.UserInstallationRoot);
        Assert.AreNotEqual(ForkIdentity.DataRoot, ForkIdentity.UserInstallationRoot);
    }

    [TestMethod]
    public void StartupCommandQuotesOnlyExpectedInstalledExecutable()
    {
        var parent = Directory.CreateTempSubdirectory("fork-startup-");
        try
        {
            var root = parent.CreateSubdirectory(ForkIdentity.Prefix).FullName;
            var executable = Path.Combine(root, ForkIdentity.CoreExecutableName);
            File.WriteAllText(executable, "synthetic placeholder");
            Assert.IsTrue(ForkIdentity.TryGetStartupCommand(executable, root, out var command));
            Assert.AreEqual("\"" + executable + "\"", command);
            Assert.IsFalse(ForkIdentity.TryGetStartupCommand(Path.Combine(parent.FullName, ForkIdentity.CoreExecutableName), root, out _));
            Assert.IsFalse(ForkIdentity.TryGetStartupCommand(Path.Combine(root, "Lively.exe"), root, out _));
        }
        finally { parent.Delete(true); }
    }

    [TestMethod]
    public void MissingOrDirectoryExecutableFailsClosed()
    {
        var parent = Directory.CreateTempSubdirectory("fork-path-");
        try
        {
            var root = parent.CreateSubdirectory(ForkIdentity.Prefix);
            Assert.IsFalse(ForkIdentity.TryResolveInstalledCore(root.FullName, root.FullName, out _));
            root.CreateSubdirectory(ForkIdentity.CoreExecutableName);
            Assert.IsFalse(ForkIdentity.TryResolveInstalledCore(root.FullName, root.FullName, out _));
        }
        finally { parent.Delete(true); }
    }

    [TestMethod]
    public void ReparseExecutableIsRejected()
    {
        var parent = Directory.CreateTempSubdirectory("fork-link-");
        try
        {
            var root = parent.CreateSubdirectory(ForkIdentity.Prefix).FullName;
            var target = Path.Combine(parent.FullName, "target.exe");
            File.WriteAllText(target, "synthetic placeholder");
            var link = Path.Combine(root, ForkIdentity.CoreExecutableName);
            File.CreateSymbolicLink(link, target);
            try
            {
                Assert.IsFalse(ForkIdentity.TryResolveInstalledCore(root, root, out _));
                Assert.IsFalse(ForkIdentity.TryGetStartupCommand(link, root, out _));
            }
            finally { File.Delete(link); }
        }
        finally { parent.Delete(true); }
    }

    [TestMethod]
    public void ReparseAncestorIsRejected()
    {
        var parent = Directory.CreateTempSubdirectory("fork-dirlink-");
        try
        {
            var target = parent.CreateSubdirectory("target");
            var root = target.CreateSubdirectory(ForkIdentity.Prefix).FullName;
            File.WriteAllText(Path.Combine(root, ForkIdentity.CoreExecutableName), "synthetic placeholder");
            var link = Path.Combine(parent.FullName, "link");
            Directory.CreateSymbolicLink(link, target.FullName);
            try
            {
                var redirected = Path.Combine(link, ForkIdentity.Prefix);
                Assert.IsFalse(ForkIdentity.TryResolveInstalledCore(redirected, redirected, out _));
            }
            finally { Directory.Delete(link); }
        }
        finally { parent.Delete(true); }
    }
}
