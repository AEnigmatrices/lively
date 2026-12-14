using Lively.RPC;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class InteractiveWallpaperSessionTests
{
    [TestMethod]
    public void CompetingSessionIsRejectedUntilOwnerReleases()
    {
        var gate = new InteractiveWallpaperSession();
        using (var first = gate.TryEnter(CancellationToken.None))
        {
            Assert.IsNotNull(first);
            Assert.IsNull(gate.TryEnter(CancellationToken.None));
        }
        using var next = gate.TryEnter(CancellationToken.None);
        Assert.IsNotNull(next);
    }

    [TestMethod]
    public void OldLeaseCannotReleaseNewOwner()
    {
        var gate = new InteractiveWallpaperSession();
        var old = gate.TryEnter(CancellationToken.None)!;
        old.Dispose();
        using var current = gate.TryEnter(CancellationToken.None);
        Assert.IsNotNull(current);
        old.Dispose();
        Assert.IsNull(gate.TryEnter(CancellationToken.None));
    }

    [TestMethod]
    public void PreCancelledAdmissionDoesNotOccupyGate()
    {
        var gate = new InteractiveWallpaperSession();
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        try
        {
            using var unexpected = gate.TryEnter(stop.Token);
            Assert.Fail("Expected cancellation.");
        }
        catch (OperationCanceledException error) { Assert.AreEqual(stop.Token, error.CancellationToken); }
        using var next = gate.TryEnter(CancellationToken.None);
        Assert.IsNotNull(next);
    }

    [TestMethod]
    public async Task ConcurrentContendersCannotAcquireWhileLeaseIsHeld()
    {
        var gate = new InteractiveWallpaperSession();
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = Enumerable.Range(0, 32).Select(async _ =>
        {
            await start.Task;
            return gate.TryEnter(CancellationToken.None);
        }).ToArray();
        start.TrySetResult();
        var leases = await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(10));
        try
        {
            Assert.AreEqual(1, leases.Count(x => x != null));
            Assert.IsNull(gate.TryEnter(CancellationToken.None));
        }
        finally
        {
            foreach (var lease in leases)
                lease?.Dispose();
        }
        using var next = gate.TryEnter(CancellationToken.None);
        Assert.IsNotNull(next);
    }

    [TestMethod]
    public void FailedCloseStillAttemptsDispose()
    {
        var failure = new InvalidOperationException("Synthetic close failure.");
        var reports = new List<Exception>();
        int disposals = 0;
        var cleaned = InteractiveWallpaperSession.CleanupPlayer(() => throw failure,
            () => disposals++, reports.Add);
        Assert.IsFalse(cleaned);
        Assert.AreEqual(1, disposals);
        Assert.AreEqual(1, reports.Count);
        Assert.AreSame(failure, reports[0]);
    }

    [TestMethod]
    public void FailedDisposeReportsFailureAndSuccessfulCleanupReturnsTrue()
    {
        var failure = new InvalidOperationException("Synthetic dispose failure.");
        var reports = new List<Exception>();
        int closes = 0;
        Assert.IsFalse(InteractiveWallpaperSession.CleanupPlayer(() => closes++,
            () => throw failure, reports.Add));
        Assert.AreEqual(1, closes);
        Assert.AreEqual(1, reports.Count);
        Assert.AreSame(failure, reports[0]);
        Assert.IsTrue(InteractiveWallpaperSession.CleanupPlayer(() => closes++,
            () => { }, reports.Add));
        Assert.AreEqual(2, closes);
        Assert.AreEqual(1, reports.Count);
    }
}
