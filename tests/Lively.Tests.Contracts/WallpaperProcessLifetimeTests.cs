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

    [TestMethod]
    public void WallpaperLaunchClaimCannotBeRepeated()
    {
        var guard = new WallpaperLaunchGuard();
        guard.Claim();
        Assert.ThrowsExactly<InvalidOperationException>(() => guard.Claim());
    }

    [TestMethod]
    public async Task ConcurrentLaunchClaimsHaveExactlyOneWinner()
    {
        var guard = new WallpaperLaunchGuard();
        int successes = 0, rejected = 0;
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            try { guard.Claim(); Interlocked.Increment(ref successes); }
            catch (InvalidOperationException) { Interlocked.Increment(ref rejected); }
        }))).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.AreEqual(1, successes);
        Assert.AreEqual(7, rejected);
    }

    [TestMethod]
    public void UnstartedProcessCanReleaseHandlersWithoutExitEvent()
    {
        using var child = CreateChild();
        var detached = false;
        Assert.IsTrue(WallpaperProcessLifetime.DisposeIfUnstarted(child, () => detached = true));
        Assert.IsTrue(detached);
    }

    [TestMethod]
    public void AssociatedLiveProcessIsNotDisposedByUnstartedCleanup()
    {
        using var child = CreateChild();
        child.Start();
        try
        {
            Assert.IsFalse(WallpaperProcessLifetime.DisposeIfUnstarted(child,
                () => Assert.Fail("Live process handlers must remain attached.")));
            Assert.IsFalse(child.HasExited);
        }
        finally { StopIfStarted(child); }
    }

    [TestMethod]
    public async Task RejectedRegistrationStillCapturesOwnedHandleBeforeCleanup()
    {
        using var child = CreateChild();
        var watchdog = new RecordingWatchdog { Accept = false };
        OwnedProcessShutdown? retained = null;
        try
        {
            Assert.ThrowsExactly<InvalidOperationException>(() =>
                WallpaperProcessLifetime.Start(child, watchdog, actual =>
                {
                    Assert.AreSame(child, actual);
                    Assert.IsFalse(actual.HasExited);
                    retained = OwnedProcessShutdown.Capture(actual);
                }));
            Assert.IsNotNull(retained);
            Assert.AreEqual(OwnedShutdownOutcome.AlreadyExited,
                await retained.StopAsync(0, 2000).WaitAsync(TimeSpan.FromSeconds(5)));
        }
        finally
        {
            retained?.Dispose();
            StopIfStarted(child);
        }
    }

    [TestMethod]
    public void CaptureFailureAfterAcceptedRegistrationStillStopsChild()
    {
        using var child = CreateChild();
        var watchdog = new RecordingWatchdog();
        var failure = new InvalidOperationException("Synthetic capture failure.");
        try
        {
            var observed = Assert.ThrowsExactly<InvalidOperationException>(() =>
                WallpaperProcessLifetime.Start(child, watchdog, _ => throw failure));
            Assert.AreSame(failure, observed);
            Assert.AreSame(child, watchdog.Registered);
            Assert.IsTrue(child.HasExited);
        }
        finally { StopIfStarted(child); }
    }

    [TestMethod]
    public void RejectedRegistrationAndCaptureFailureStillStopChild()
    {
        using var child = CreateChild();
        var watchdog = new RecordingWatchdog { Accept = false };
        var failure = new InvalidOperationException("Synthetic fallback capture failure.");
        try
        {
            var error = Assert.ThrowsExactly<AggregateException>(() =>
                WallpaperProcessLifetime.Start(child, watchdog, _ => throw failure));
            Assert.AreEqual(2, error.InnerExceptions.Count);
            Assert.AreSame(failure, error.InnerExceptions[1]);
            Assert.IsTrue(child.HasExited);
        }
        finally { StopIfStarted(child); }
    }

    [TestMethod]
    public void ExitObservationClaimsOnlyOnceEvenOnReentry()
    {
        var guard = new WallpaperExitGuard();
        Assert.IsTrue(guard.TryClaim());
        Assert.IsFalse(guard.TryClaim());
    }

    [TestMethod]
    public async Task NativeEventAndHandleConfirmationHaveOneExitObserver()
    {
        var guard = new WallpaperExitGuard();
        var claims = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(_ => Task.Run(guard.TryClaim))).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.AreEqual(1, claims.Count(claim => claim));
    }

    [TestMethod]
    public void StartupCancellationBeforeBeginPreventsAllocation()
    {
        var startup = new WallpaperStartupCancellation();
        startup.Cancel();
        Assert.ThrowsExactly<OperationCanceledException>(() => startup.Begin());
        startup.Complete();
        startup.Cancel();
    }

    [TestMethod]
    public void StartupCancellationRemainsUsableUntilConsumerCompletes()
    {
        var startup = new WallpaperStartupCancellation();
        var token = startup.Begin();
        int notifications = 0;
        using (token.Register(() => notifications++))
        {
            startup.Cancel();
            startup.Cancel();
            Assert.IsTrue(token.IsCancellationRequested);
            Assert.AreEqual(1, notifications);
        }
        startup.Complete();
        startup.Complete();
        startup.Cancel();
        Assert.ThrowsExactly<InvalidOperationException>(() => startup.Begin());
    }

    [TestMethod]
    public void CompletedStartupDoesNotCancelAnAlreadyFinishedConsumer()
    {
        var startup = new WallpaperStartupCancellation();
        var token = startup.Begin();
        startup.Complete();
        startup.Cancel();
        Assert.IsFalse(token.IsCancellationRequested);
        Assert.ThrowsExactly<InvalidOperationException>(() => startup.Begin());
    }
}
