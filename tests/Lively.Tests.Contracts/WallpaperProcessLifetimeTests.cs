using System.Diagnostics;
using Lively.Core.Watchdog;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class WallpaperProcessLifetimeTests
{
    private sealed class RecordingWatchdog : IWatchdogService
    {
        public bool Available { get; set; } = true;
        public bool Accept { get; set; } = true;
        public bool IsRunning { get; private set; }
        public Process? Registered { get; private set; }
        public void Start() => IsRunning = Available;
        public bool Add(Process process)
        {
            Assert.IsFalse(process.HasExited);
            Registered = process;
            return Accept;
        }
        public void Remove(Process process) { }
        public void Clear() { }
    }

    private static Process CreateChild() => new()
    {
        StartInfo = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
            Arguments = "/d /c pause",
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            CreateNoWindow = true,
            UseShellExecute = false
        }
    };

    private static void StopIfStarted(Process child)
    {
        try
        {
            if (!child.HasExited)
            {
                child.Kill();
                Assert.IsTrue(child.WaitForExit(5000));
            }
        }
        catch (InvalidOperationException) { /* Process never started. */ }
    }

    [TestMethod]
    public void RegistersActualStartedProcessBeforeReturning()
    {
        using var child = CreateChild();
        var watchdog = new RecordingWatchdog();
        try
        {
            WallpaperProcessLifetime.Start(child, watchdog);
            Assert.AreSame(child, watchdog.Registered);
            Assert.IsFalse(child.HasExited);
        }
        finally { StopIfStarted(child); }
    }

    [TestMethod]
    public void UnavailableWatchdogPreventsProcessLaunch()
    {
        using var child = CreateChild();
        var watchdog = new RecordingWatchdog { Available = false };
        try
        {
            Assert.ThrowsExactly<InvalidOperationException>(() => WallpaperProcessLifetime.Start(child, watchdog));
            Assert.IsNull(watchdog.Registered);
            Assert.ThrowsExactly<InvalidOperationException>(() => { _ = child.Id; });
        }
        finally { StopIfStarted(child); }
    }

    [TestMethod]
    public void FailedRegistrationStopsOnlyLaunchedChild()
    {
        using var child = CreateChild();
        using var unrelated = CreateChild();
        unrelated.Start();
        try
        {
            var watchdog = new RecordingWatchdog { Accept = false };
            Assert.ThrowsExactly<InvalidOperationException>(() => WallpaperProcessLifetime.Start(child, watchdog));
            Assert.AreSame(child, watchdog.Registered);
            Assert.IsTrue(child.HasExited);
            Assert.IsFalse(unrelated.HasExited);
        }
        finally
        {
            StopIfStarted(child);
            StopIfStarted(unrelated);
        }
    }
}
