using Lively.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class ScreensaverWindowOwnershipTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    [TestMethod]
    public void CloseRequiresConfirmationAndRetainsUnclosedWindow()
    {
        var owned = new ScreensaverWindowOwnership<object>();
        var window = new object();
        owned.Track(window);
        Assert.ThrowsExactly<InvalidOperationException>(() => owned.Close(window, _ => { }));
        Assert.AreEqual(1, owned.Count);
        owned.Close(window, owned.ConfirmClosed);
        Assert.AreEqual(0, owned.Count);
    }

    [TestMethod]
    public void FailedCloseDoesNotPreventOtherWindowsClosingAndCanRetry()
    {
        var owned = new ScreensaverWindowOwnership<object>();
        var first = new object();
        var second = new object();
        owned.Track(first);
        owned.Track(second);
        var failure = new InvalidOperationException("Synthetic close failure.");
        var actual = Assert.ThrowsExactly<InvalidOperationException>(() => owned.CloseAll(window =>
        {
            if (ReferenceEquals(window, first))
                throw failure;
            owned.ConfirmClosed(window);
        }));
        Assert.AreSame(failure, actual);
        Assert.AreEqual(1, owned.Count);
        owned.CloseAll(window =>
        {
            Assert.AreSame(first, window);
            owned.ConfirmClosed(window);
        });
        Assert.AreEqual(0, owned.Count);
    }

    [TestMethod]
    public async Task FailedAsyncInitializationClosesBeforePropagatingOriginalError()
    {
        var owned = new ScreensaverWindowOwnership<object>();
        var window = new object();
        owned.Track(window);
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var failure = new InvalidOperationException("Synthetic load failure.");
        var operation = owned.InitializeAsync(window, () => pending.Task, owned.ConfirmClosed);
        Assert.AreEqual(1, owned.Count);
        pending.TrySetException(failure);
        var actual = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => operation.WaitAsync(Guard));
        Assert.AreSame(failure, actual);
        Assert.AreEqual(0, owned.Count);
    }

    [TestMethod]
    public void FailedInitializationAndCleanupPreserveBothFailures()
    {
        var owned = new ScreensaverWindowOwnership<object>();
        var window = new object();
        owned.Track(window);
        var load = new InvalidOperationException("Synthetic load failure.");
        var cleanup = new InvalidOperationException("Synthetic close failure.");
        var actual = Assert.ThrowsExactly<ScreensaverWindowCleanupException>(() =>
            owned.Initialize(window, () => throw load, _ => throw cleanup));
        var errors = (AggregateException)actual.InnerException!;
        Assert.AreSame(load, errors.InnerExceptions[0]);
        Assert.AreSame(cleanup, errors.InnerExceptions[1]);
        Assert.AreEqual(1, owned.Count);
    }

    [TestMethod]
    public async Task StartupRollbackRetainsAdmissionUntilSuccessfulCleanup()
    {
        var coordinator = new ScreensaverTransitionCoordinator();
        var failure = new InvalidOperationException("Synthetic startup failure.");
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var start = coordinator.StartAsync(_ => Task.FromException<bool>(failure), () =>
        {
            entered.TrySetResult();
            return release.Task;
        });
        try
        {
            await entered.Task.WaitAsync(Guard);
            Assert.AreSame(start, coordinator.StartAsync(_ => throw new InvalidOperationException()));
            Assert.IsTrue(coordinator.HasActivity);
            Assert.IsFalse(start.IsCompleted);
            release.TrySetResult();
            var actual = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => start.WaitAsync(Guard));
            Assert.AreSame(failure, actual);
            Assert.IsFalse(coordinator.HasActivity);
            await coordinator.StartAsync(_ => Task.FromResult(true)).WaitAsync(Guard);
            Assert.IsTrue(coordinator.IsRunning);
        }
        finally { release.TrySetResult(); }
    }

    [TestMethod]
    public async Task FailedRollbackRetainsCleanupRequirementAndBothErrors()
    {
        var coordinator = new ScreensaverTransitionCoordinator();
        var start = new InvalidOperationException("Synthetic startup failure.");
        var cleanup = new InvalidOperationException("Synthetic rollback failure.");
        var error = await Assert.ThrowsExactlyAsync<AggregateException>(() =>
            coordinator.StartAsync(_ => Task.FromException<bool>(start), () => Task.FromException(cleanup)));
        Assert.AreSame(start, error.InnerExceptions[0]);
        Assert.AreSame(cleanup, error.InnerExceptions[1]);
        Assert.IsTrue(coordinator.HasActivity);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => coordinator.StartAsync(_ => Task.FromResult(true)));
        await coordinator.StopAsync(_ => Task.CompletedTask, () => Task.CompletedTask).WaitAsync(Guard);
        Assert.IsFalse(coordinator.HasActivity);
    }

    [TestMethod]
    public async Task AsyncCloseRetainsOwnershipUntilCompletionAndConfirmation()
    {
        var owned = new ScreensaverWindowOwnership<object>();
        var window = new object();
        owned.Track(window);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var close = owned.CloseAsync(window, async item =>
        {
            await release.Task;
            owned.ConfirmClosed(item);
        });
        try
        {
            Assert.IsFalse(close.IsCompleted);
            Assert.AreEqual(1, owned.Count);
            release.TrySetResult();
            await close.WaitAsync(Guard);
            Assert.AreEqual(0, owned.Count);
        }
        finally { release.TrySetResult(); }
    }

    [TestMethod]
    public async Task AsyncCloseWithoutConfirmationFailsAndAllowsDirectRetry()
    {
        var owned = new ScreensaverWindowOwnership<object>();
        var window = new object();
        owned.Track(window);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            owned.CloseAsync(window, _ => Task.CompletedTask).WaitAsync(Guard));
        Assert.AreEqual(1, owned.Count);
        owned.Close(window, owned.ConfirmClosed);
        Assert.AreEqual(0, owned.Count);
    }

    [TestMethod]
    public async Task AsyncCloseFaultRetainsOwnershipAndPropagatesOriginalError()
    {
        var owned = new ScreensaverWindowOwnership<object>();
        var window = new object();
        owned.Track(window);
        var failure = new TimeoutException("Synthetic animation timeout.");
        var error = await Assert.ThrowsExactlyAsync<TimeoutException>(() =>
            owned.CloseAsync(window, _ => Task.FromException(failure)).WaitAsync(Guard));
        Assert.AreSame(failure, error);
        Assert.AreEqual(1, owned.Count);
        owned.Close(window, owned.ConfirmClosed);
        Assert.AreEqual(0, owned.Count);
    }

    [TestMethod]
    public async Task AsyncCloseSkipsAlreadyConfirmedWindow()
    {
        var owned = new ScreensaverWindowOwnership<object>();
        var window = new object();
        owned.Track(window);
        owned.ConfirmClosed(window);
        await owned.CloseAsync(window, _ => throw new InvalidOperationException("Already closed."));
        Assert.AreEqual(0, owned.Count);
    }

    [TestMethod]
    public async Task StopWaitsForAbortedStartUntilFadeCloseConfirmed()
    {
        var coordinator = new ScreensaverTransitionCoordinator();
        var owned = new ScreensaverWindowOwnership<object>();
        var window = new object();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var start = coordinator.StartAsync(async requested =>
        {
            owned.Track(window);
            entered.TrySetResult();
            await requested;
            await owned.CloseAsync(window, async item =>
            {
                await release.Task;
                owned.ConfirmClosed(item);
            });
            return false;
        });
        try
        {
            await entered.Task.WaitAsync(Guard);
            var stop = coordinator.StopAsync(_ => throw new InvalidOperationException("Aborted start must not stop twice."),
                () => throw new InvalidOperationException("Aborted start must not notify."));
            Assert.IsFalse(start.IsCompleted);
            Assert.IsFalse(stop.IsCompleted);
            Assert.IsTrue(coordinator.HasActivity);
            Assert.AreEqual(1, owned.Count);
            release.TrySetResult();
            await Task.WhenAll(start, stop).WaitAsync(Guard);
            Assert.AreEqual(0, owned.Count);
            Assert.IsFalse(coordinator.HasActivity);
        }
        finally { release.TrySetResult(); }
    }

    [TestMethod]
    public async Task SettingsPreviewDrainIsIndependentOfFullScreenRegistry()
    {
        var previews = new ScreensaverWindowOwnership<object>();
        var fullScreen = new ScreensaverWindowOwnership<object>();
        var preview = new object();
        var wallpaper = new object();
        previews.Track(preview);
        fullScreen.Track(wallpaper);
        fullScreen.CloseAll(fullScreen.ConfirmClosed);
        Assert.AreEqual(1, previews.Count);
        Assert.AreEqual(0, fullScreen.Count);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var shutdown = previews.DrainWithAsync(previews.ConfirmClosed, () => release.Task);
        try
        {
            Assert.AreEqual(0, previews.Count);
            Assert.IsFalse(shutdown.IsCompleted);
        }
        finally
        {
            release.TrySetResult();
            await shutdown.WaitAsync(Guard);
        }
    }

    [TestMethod]
    public async Task PreviewCleanupFailureStillDrainsFullScreenAndRetainsPreview()
    {
        var previews = new ScreensaverWindowOwnership<object>();
        var preview = new object();
        var failure = new InvalidOperationException("Synthetic preview close fault.");
        previews.Track(preview);
        int drains = 0;
        var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            previews.DrainWithAsync(item => throw failure, () =>
            {
                drains++;
                return Task.CompletedTask;
            }).WaitAsync(Guard));
        Assert.AreSame(failure, error);
        Assert.AreEqual(1, drains);
        Assert.AreEqual(1, previews.Count);
        previews.CloseAll(previews.ConfirmClosed);
        Assert.AreEqual(0, previews.Count);
    }

    [TestMethod]
    public async Task PreviewAndFullScreenDrainFailuresAreBothRetained()
    {
        var previews = new ScreensaverWindowOwnership<object>();
        previews.Track(new object());
        var previewFailure = new InvalidOperationException("Synthetic preview close fault.");
        var drainFailure = new InvalidOperationException("Synthetic full-screen drain fault.");
        var error = await Assert.ThrowsExactlyAsync<AggregateException>(() =>
            previews.DrainWithAsync(item => throw previewFailure,
                () => Task.FromException(drainFailure)).WaitAsync(Guard));
        Assert.AreSame(previewFailure, error.InnerExceptions[0]);
        Assert.AreSame(drainFailure, error.InnerExceptions[1]);
        Assert.AreEqual(1, previews.Count);
    }
}
