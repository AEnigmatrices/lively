using Lively.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class ScreensaverTransitionCoordinatorTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);
    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static Task Notify() => Task.CompletedTask;

    [TestMethod]
    public async Task DuplicateStartSharesFullCompletionAndPublishesAfterLoad()
    {
        var coordinator = new ScreensaverTransitionCoordinator();
        var loaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = coordinator.StartAsync(_ => loaded.Task);
        try
        {
            Assert.AreSame(first, coordinator.StartAsync(_ => throw new InvalidOperationException("Duplicate launch.")));
            Assert.IsFalse(first.IsCompleted);
            Assert.IsTrue(coordinator.HasActivity);
            Assert.IsFalse(coordinator.IsRunning);
            loaded.TrySetResult(true);
            await first.WaitAsync(Guard);
            Assert.IsTrue(coordinator.IsRunning);
        }
        finally { loaded.TrySetResult(true); }
    }

    [TestMethod]
    public async Task ConcurrentStartsAdmitOneCallback()
    {
        var coordinator = new ScreensaverTransitionCoordinator();
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = Signal();
        var go = Signal();
        int calls = 0;
        var requests = Enumerable.Range(0, 32).Select(async _ =>
        {
            await go.Task;
            return coordinator.StartAsync(_ =>
            {
                Interlocked.Increment(ref calls);
                entered.TrySetResult();
                return release.Task;
            });
        }).ToArray();
        try
        {
            go.TrySetResult();
            var waits = await Task.WhenAll(requests).WaitAsync(Guard);
            await entered.Task.WaitAsync(Guard);
            Assert.AreEqual(1, Volatile.Read(ref calls));
            Assert.IsTrue(waits.All(x => ReferenceEquals(x, waits[0])));
            release.TrySetResult(true);
            await Task.WhenAll(waits).WaitAsync(Guard);
        }
        finally { release.TrySetResult(true); }
    }

    [TestMethod]
    public async Task StopSignalsPendingFadeAndDoesNotStopUnstartedResources()
    {
        var coordinator = new ScreensaverTransitionCoordinator();
        var observed = Signal();
        int cleanups = 0, notices = 0;
        var start = coordinator.StartAsync(async stop =>
        {
            await stop;
            observed.TrySetResult();
            return false;
        });
        var stopped = coordinator.StopAsync(_ => { cleanups++; return Task.CompletedTask; },
            () => { notices++; return Task.CompletedTask; });
        await observed.Task.WaitAsync(Guard);
        await Task.WhenAll(start, stopped).WaitAsync(Guard);
        Assert.AreEqual(0, cleanups);
        Assert.AreEqual(0, notices);
        Assert.IsFalse(coordinator.HasActivity);
    }

    [TestMethod]
    public async Task StopDuringAdmittedLoadWaitsAndDuplicatesShareCompletion()
    {
        var coordinator = new ScreensaverTransitionCoordinator();
        var load = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var cleanup = Signal();
        var entered = Signal();
        var start = coordinator.StartAsync(_ => load.Task);
        int calls = 0;
        var stop = coordinator.StopAsync(wasRunning =>
        {
            Assert.IsTrue(wasRunning);
            Interlocked.Increment(ref calls);
            entered.TrySetResult();
            return cleanup.Task;
        }, Notify);
        try
        {
            Assert.AreSame(stop, coordinator.StopAsync(_ => throw new InvalidOperationException(), Notify));
            Assert.IsFalse(stop.IsCompleted);
            Assert.AreEqual(0, Volatile.Read(ref calls));
            load.TrySetResult(true);
            await start.WaitAsync(Guard);
            await entered.Task.WaitAsync(Guard);
            Assert.IsTrue(coordinator.IsRunning);
            Assert.IsFalse(stop.IsCompleted);
            cleanup.TrySetResult();
            await stop.WaitAsync(Guard);
            Assert.AreEqual(1, Volatile.Read(ref calls));
            Assert.IsFalse(coordinator.HasActivity);
        }
        finally { load.TrySetResult(true); cleanup.TrySetResult(); }
    }

    [TestMethod]
    public async Task FailedStartRequiresCleanupBeforeAnotherLaunch()
    {
        var coordinator = new ScreensaverTransitionCoordinator();
        var failure = new InvalidOperationException("Synthetic startup failure.");
        var actual = await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => coordinator.StartAsync(_ => Task.FromException<bool>(failure)));
        Assert.AreSame(failure, actual);
        Assert.IsTrue(coordinator.HasActivity);
        Assert.IsFalse(coordinator.IsRunning);
        int launches = 0;
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => coordinator.StartAsync(_ =>
        {
            launches++;
            return Task.FromResult(true);
        }));
        Assert.AreEqual(0, launches);
        await coordinator.StopAsync(wasRunning =>
        {
            Assert.IsFalse(wasRunning);
            return Task.CompletedTask;
        }, Notify).WaitAsync(Guard);
        Assert.IsFalse(coordinator.HasActivity);
        await coordinator.StartAsync(_ => Task.FromResult(true)).WaitAsync(Guard);
        Assert.IsTrue(coordinator.IsRunning);
    }

    [TestMethod]
    public async Task FailedStopRetainsRunningStateAndCanRetry()
    {
        var coordinator = new ScreensaverTransitionCoordinator();
        await coordinator.StartAsync(_ => Task.FromResult(true)).WaitAsync(Guard);
        var failure = new InvalidOperationException("Synthetic cleanup failure.");
        var actual = await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => coordinator.StopAsync(_ => Task.FromException(failure), Notify));
        Assert.AreSame(failure, actual);
        Assert.IsTrue(coordinator.IsRunning);
        Assert.IsTrue(coordinator.HasActivity);
        await coordinator.StopAsync(_ => Task.CompletedTask, Notify).WaitAsync(Guard);
        Assert.IsFalse(coordinator.HasActivity);
    }

    [TestMethod]
    public async Task NotificationFollowsPublicationAndFailureDoesNotUndoCleanup()
    {
        var coordinator = new ScreensaverTransitionCoordinator();
        await coordinator.StartAsync(_ => Task.FromResult(true)).WaitAsync(Guard);
        var failure = new InvalidOperationException("Synthetic notification failure.");
        bool cleaned = false;
        var actual = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            coordinator.StopAsync(_ => { cleaned = true; return Task.CompletedTask; }, () =>
            {
                Assert.IsTrue(cleaned);
                Assert.IsFalse(coordinator.IsRunning);
                Assert.IsTrue(coordinator.HasActivity);
                return Task.FromException(failure);
            }));
        Assert.AreSame(failure, actual);
        Assert.IsFalse(coordinator.HasActivity);
    }

    [TestMethod]
    public async Task StartDuringStopIsNotQueuedAsRestart()
    {
        var coordinator = new ScreensaverTransitionCoordinator();
        await coordinator.StartAsync(_ => Task.FromResult(true)).WaitAsync(Guard);
        var release = Signal();
        var stop = coordinator.StopAsync(_ => release.Task, Notify);
        int launches = 0;
        try
        {
            await coordinator.StartAsync(_ => { launches++; return Task.FromResult(true); }).WaitAsync(Guard);
            Assert.AreEqual(0, launches);
            Assert.IsFalse(stop.IsCompleted);
            release.TrySetResult();
            await stop.WaitAsync(Guard);
            Assert.IsFalse(coordinator.HasActivity);
        }
        finally { release.TrySetResult(); }
    }

    [TestMethod]
    public async Task SealedIdleCoordinatorRejectsFutureStarts()
    {
        var coordinator = new ScreensaverTransitionCoordinator();
        coordinator.Seal();
        coordinator.Seal();
        Assert.IsTrue(coordinator.IsSealed);
        await coordinator.StartAsync(request => throw new InvalidOperationException("Sealed admission."));
        Assert.IsFalse(coordinator.HasActivity);
        await coordinator.StopAsync(running => throw new InvalidOperationException("Idle cleanup."), Notify);
    }

    [TestMethod]
    public async Task SealSignalsAdmittedFadeAndPreventsRestart()
    {
        var coordinator = new ScreensaverTransitionCoordinator();
        var signalled = Signal();
        var release = Signal();
        var start = coordinator.StartAsync(async request =>
        {
            await request;
            signalled.TrySetResult();
            await release.Task;
            return false;
        });
        try
        {
            coordinator.Seal();
            await signalled.Task.WaitAsync(Guard);
            await coordinator.StartAsync(request => throw new InvalidOperationException("Sealed admission."));
            var stop = coordinator.StopAsync(running => throw new InvalidOperationException("Aborted fade."), Notify);
            Assert.IsFalse(stop.IsCompleted);
            release.TrySetResult();
            await Task.WhenAll(start, stop).WaitAsync(Guard);
            Assert.IsFalse(coordinator.HasActivity);
            Assert.IsTrue(coordinator.IsSealed);
        }
        finally { release.TrySetResult(); }
    }

    [TestMethod]
    public async Task SealedRunningCoordinatorRetainsCleanupFailureAndAllowsRetry()
    {
        var coordinator = new ScreensaverTransitionCoordinator();
        await coordinator.StartAsync(request => Task.FromResult(true));
        coordinator.Seal();
        var failure = new InvalidOperationException("Synthetic cleanup failure.");
        Assert.AreSame(failure, await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            coordinator.StopAsync(running => Task.FromException(failure), Notify)));
        Assert.IsTrue(coordinator.HasActivity);
        await coordinator.StartAsync(request => throw new InvalidOperationException("Sealed admission."));
        await coordinator.StopAsync(running =>
        {
            Assert.IsTrue(running);
            return Task.CompletedTask;
        }, Notify).WaitAsync(Guard);
        Assert.IsFalse(coordinator.HasActivity);
        Assert.IsTrue(coordinator.IsSealed);
    }
}
