using System.Diagnostics;
using Lively.Core.Watchdog;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class OwnedProcessShutdownTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    [TestMethod]
    public async Task AlreadyExitedDoesNotWaitOrTerminate()
    {
        var waits = new List<int>();
        using var shutdown = new OwnedProcessShutdown(ms => { waits.Add(ms); return true; },
            () => throw new InvalidOperationException("Unexpected termination."), () => { });
        Assert.AreEqual(OwnedShutdownOutcome.AlreadyExited, await shutdown.StopAsync().WaitAsync(Guard));
        CollectionAssert.AreEqual(new[] { 0 }, waits);
    }

    [TestMethod]
    public async Task GracefulExitDoesNotEscalate()
    {
        var waits = new List<int>();
        using var shutdown = new OwnedProcessShutdown(ms => { waits.Add(ms); return ms == 25; },
            () => throw new InvalidOperationException("Unexpected termination."), () => { });
        Assert.AreEqual(OwnedShutdownOutcome.GracefulExit, await shutdown.StopAsync(25, 50).WaitAsync(Guard));
        CollectionAssert.AreEqual(new[] { 0, 25 }, waits);
    }

    [TestMethod]
    public async Task GraceTimeoutEscalatesOnceAndChecksExit()
    {
        var waits = new List<int>();
        var kills = 0;
        using var shutdown = new OwnedProcessShutdown(ms => { waits.Add(ms); return kills > 0; },
            () => kills++, () => { });
        var first = shutdown.StopAsync(25, 50);
        Assert.AreEqual(OwnedShutdownOutcome.ForcedExit, await first.WaitAsync(Guard));
        Assert.AreSame(first, shutdown.StopAsync(25, 50));
        Assert.AreEqual(1, kills);
        CollectionAssert.AreEqual(new[] { 0, 25, 50 }, waits);
    }

    [TestMethod]
    public async Task FailedExitConfirmationCanBeRetried()
    {
        var kills = 0;
        var exited = false;
        using var shutdown = new OwnedProcessShutdown(_ => exited, () => kills++, () => { });
        await Assert.ThrowsExactlyAsync<TimeoutException>(() => shutdown.StopAsync(0, 0).WaitAsync(Guard));
        exited = true;
        Assert.AreEqual(OwnedShutdownOutcome.AlreadyExited, await shutdown.StopAsync(0, 0).WaitAsync(Guard));
        Assert.AreEqual(1, kills);
    }

    [TestMethod]
    public async Task FailedTerminationCanBeRetried()
    {
        var kills = 0;
        using var shutdown = new OwnedProcessShutdown(_ => kills >= 2,
            () => { if (++kills == 1) throw new InvalidOperationException("Synthetic termination failure."); }, () => { });
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => shutdown.StopAsync(0, 0).WaitAsync(Guard));
        Assert.AreEqual(OwnedShutdownOutcome.ForcedExit, await shutdown.StopAsync(0, 0).WaitAsync(Guard));
        Assert.AreEqual(2, kills);
    }

    [TestMethod]
    public async Task ConcurrentCallsShareAttemptAndProtectHandle()
    {
        using var entered = new ManualResetEventSlim();
        using var proceed = new ManualResetEventSlim();
        var releases = 0;
        using var shutdown = new OwnedProcessShutdown(_ =>
        {
            entered.Set();
            if (!proceed.Wait(Guard))
                throw new TimeoutException("Test signal not received.");
            return true;
        }, () => throw new InvalidOperationException("Unexpected termination."), () => releases++);

        var first = shutdown.StopAsync();
        try
        {
            Assert.IsTrue(entered.Wait(Guard));
            Assert.AreSame(first, shutdown.StopAsync());
            Assert.ThrowsExactly<InvalidOperationException>(() => shutdown.Dispose());
            Assert.AreEqual(0, releases);
        }
        finally
        {
            proceed.Set();
            await first.WaitAsync(Guard);
        }

        shutdown.Dispose();
        shutdown.Dispose();
        Assert.AreEqual(1, releases);
        Assert.ThrowsExactly<ObjectDisposedException>(() => shutdown.StopAsync());
    }

    [TestMethod]
    public void InfiniteWaitBudgetsAreRejected()
    {
        using var shutdown = new OwnedProcessShutdown(_ => false, () => { }, () => { });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shutdown.StopAsync(-1, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shutdown.StopAsync(0, -1));
    }

    private static Process StartChild()
    {
        var child = new Process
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
        if (!child.Start())
        {
            child.Dispose();
            throw new InvalidOperationException("Synthetic child did not start.");
        }
        return child;
    }

    private static void StopChild(Process child)
    {
        if (!child.HasExited)
        {
            child.Kill();
            Assert.IsTrue(child.WaitForExit(5000));
        }
    }

    [TestMethod]
    public async Task RetainedHandleStopsOnlyCapturedChildAfterOriginalProcessDisposal()
    {
        using var child = StartChild();
        using var unrelated = StartChild();
        // Retain a separate observation/cleanup handle for the test, never reopen by PID.
        using var observation = OwnedProcessShutdown.Capture(child);
        try
        {
            using var shutdown = OwnedProcessShutdown.Capture(child);
            child.Dispose();
            Assert.AreEqual(OwnedShutdownOutcome.ForcedExit, await shutdown.StopAsync(0, 5000).WaitAsync(Guard));
            Assert.AreEqual(OwnedShutdownOutcome.AlreadyExited, await observation.StopAsync(0, 5000).WaitAsync(Guard));
            Assert.IsFalse(unrelated.HasExited);
        }
        finally
        {
            await observation.StopAsync(0, 5000).WaitAsync(Guard);
            StopChild(unrelated);
        }
    }
}
