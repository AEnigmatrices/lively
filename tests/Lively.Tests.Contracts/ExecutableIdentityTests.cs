using System.Text.Json;
using Lively.Common;
using Lively.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class ExecutableIdentityTests
{
    [TestMethod]
    public void ManagedExecutableNamesMatchContract()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory, "Fixtures", "Identity", "installation-identity.json")));
        var map = document.RootElement.GetProperty("executables");
        var actual = new Dictionary<string, string>
        {
            ["core"] = ForkIdentity.CoreExecutableName,
            ["ui"] = ForkIdentity.UiExecutableName,
            ["watchdog"] = ForkIdentity.WatchdogExecutableName,
            ["screensaver"] = ForkIdentity.ScreensaverExecutableName,
            ["commandline"] = ForkIdentity.CliExecutableName,
            ["consoleDemo"] = ForkIdentity.ConsoleDemoExecutableName,
            ["cef"] = ForkIdentity.CefExecutableName,
            ["webview2"] = ForkIdentity.WebView2ExecutableName,
            ["wmf"] = ForkIdentity.WmfExecutableName,
            ["libvlc"] = ForkIdentity.LibVlcExecutableName
        };
        Assert.AreEqual(map.EnumerateObject().Count(), actual.Count);
        foreach (var entry in actual)
            Assert.AreEqual(map.GetProperty(entry.Key).GetString(), entry.Value, entry.Key);
        Assert.AreEqual(actual.Count, actual.Values.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [TestMethod]
    public void PlayerPathsMatchForkLayoutAndNativeNames()
    {
        Assert.AreEqual(Path.Combine("plugins", "cef", ForkIdentity.CefExecutableName), Constants.PlayerPartialPaths.CefSharpPath);
        Assert.AreEqual(Path.Combine("plugins", "webview2", ForkIdentity.WebView2ExecutableName), Constants.PlayerPartialPaths.WebView2Path);
        Assert.AreEqual(Path.Combine("plugins", "wmf", ForkIdentity.WmfExecutableName), Constants.PlayerPartialPaths.WmfPath);
        Assert.AreEqual(Path.Combine("plugins", "libvlc", ForkIdentity.LibVlcExecutableName), Constants.PlayerPartialPaths.LibVlcPath);
        Assert.AreEqual(Path.Combine("plugins", "mpv", "mpv.exe"), Constants.PlayerPartialPaths.MpvPath);
        Assert.AreEqual(Path.Combine("plugins", "vlc", "vlc.exe"), Constants.PlayerPartialPaths.VlcPath);
    }
}
