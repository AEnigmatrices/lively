using System.Text.Json;
using Lively.Models;
using Lively.Utility.Screensaver;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class ScreensaverIdentityTests
{
    [TestMethod]
    public void LauncherNamesMatchForkContract()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory, "Fixtures", "Identity", "installation-identity.json")));
        var contract = document.RootElement;
        Assert.AreEqual(contract.GetProperty("installerAppId").GetString(), ForkIdentity.InstallerAppId);
        Assert.AreEqual(contract.GetProperty("executables").GetProperty("core").GetString(), ForkIdentity.CoreExecutableName);
        Assert.AreEqual(contract.GetProperty("executables").GetProperty("screensaver").GetString(), ForkIdentity.ScreensaverExecutableName);
        Assert.AreEqual(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{85D402CC-822C-5AE3-8720-743496EC35FD}_is1",
            ForkIdentity.InstallerRegistryPath);
    }

    [TestMethod]
    public void ExactForkRootAndExecutableAreRequired()
    {
        var parent = Directory.CreateTempSubdirectory("lively-screen-contract-");
        try
        {
            var root = Directory.CreateDirectory(Path.Combine(parent.FullName, ForkIdentity.Prefix)).FullName;
            Assert.IsFalse(ForkLaunchPath.TryResolve(root, root, out _));
            File.WriteAllText(Path.Combine(root, "Lively.exe"), "synthetic; not executable");
            Assert.IsFalse(ForkLaunchPath.TryResolve(root, root, out _));
            var fork = Path.Combine(root, ForkIdentity.CoreExecutableName);
            File.WriteAllText(fork, "synthetic; not executable");
            Assert.IsTrue(ForkLaunchPath.TryResolve(root, root, out var resolved));
            Assert.AreEqual(fork, resolved);
        }
        finally { parent.Delete(recursive: true); }
    }

    [TestMethod]
    public void DifferentRootCannotBeSelected()
    {
        var parent = Directory.CreateTempSubdirectory("lively-screen-contract-");
        try
        {
            var root = Directory.CreateDirectory(Path.Combine(parent.FullName, ForkIdentity.Prefix)).FullName;
            var other = Directory.CreateDirectory(Path.Combine(parent.FullName, "Lively Wallpaper")).FullName;
            File.WriteAllText(Path.Combine(other, ForkIdentity.CoreExecutableName), "synthetic");
            Assert.IsFalse(ForkLaunchPath.TryResolve(other, root, out _));
            Assert.IsFalse(ForkLaunchPath.TryResolve(other, other, out _));
        }
        finally { parent.Delete(recursive: true); }
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("relative")]
    [DataRow(@"C:relative")]
    [DataRow(@"\\server\share\AEnigmatrices.Lively")]
    public void InvalidRegistrationFailsClosed(string path)
    {
        Assert.IsFalse(ForkLaunchPath.TryResolve(path, @"C:\Synthetic\AEnigmatrices.Lively", out var executable));
        Assert.IsNull(executable);
    }
}
