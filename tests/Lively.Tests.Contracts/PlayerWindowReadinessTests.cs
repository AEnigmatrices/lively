using Lively.Core.Wallpapers;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class PlayerWindowReadinessTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(5);
    private static readonly IntPtr Window = new(123);

    [TestMethod]
    public async Task HandleBeforeWaitIsRetained()
    {
        var readiness = new PlayerWindowReadiness();
        Assert.IsTrue(readiness.TrySetHandle(Window));
        await readiness.WaitAsync(TimeSpan.Zero).WaitAsync(Guard);
        Assert.IsTrue(readiness.IsReady);
        Assert.AreEqual(Window, readiness.Handle);
    }

    [TestMethod]
    public async Task PendingWaitCompletesOnHandle()
    {
        var readiness = new PlayerWindowReadiness();
        var wait = readiness.WaitAsync(Guard);
        Assert.IsFalse(wait.IsCompleted);
        Assert.IsTrue(readiness.TrySetHandle(Window));
        await wait.WaitAsync(Guard);
        Assert.AreEqual(Window, readiness.Handle);
    }

    [TestMethod]
    public async Task EarlyExitPreservesFailureAndRejectsLateHandle()
    {
        var readiness = new PlayerWindowReadiness();
        var failure = new InvalidOperationException("Synthetic exit.");
        Assert.IsTrue(readiness.TryFail(failure));
        Assert.IsFalse(readiness.TrySetHandle(Window));
        var actual = await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => readiness.WaitAsync(Guard).WaitAsync(Guard));
        Assert.AreSame(failure, actual);
        Assert.AreEqual(IntPtr.Zero, readiness.Handle);
    }

    [TestMethod]
    public async Task ExitWhileWaitingCompletesWithFailure()
    {
        var readiness = new PlayerWindowReadiness();
        var wait = readiness.WaitAsync(Guard);
        Assert.IsTrue(readiness.TryFail(new InvalidOperationException("Synthetic exit.")));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => wait.WaitAsync(Guard));
        Assert.IsFalse(readiness.IsReady);
    }

    [TestMethod]
    public async Task ZeroBudgetRejectsLateHandle()
    {
        var readiness = new PlayerWindowReadiness();
        await Assert.ThrowsExactlyAsync<TimeoutException>(() => readiness.WaitAsync(TimeSpan.Zero).WaitAsync(Guard));
        Assert.IsTrue(readiness.IsCompleted);
        Assert.IsFalse(readiness.TrySetHandle(Window));
        Assert.AreEqual(IntPtr.Zero, readiness.Handle);
    }

    [TestMethod]
    public async Task PositiveBudgetExpiresWithoutSignal()
    {
        var readiness = new PlayerWindowReadiness();
        var error = await Assert.ThrowsExactlyAsync<TimeoutException>(
            () => readiness.WaitAsync(TimeSpan.FromMilliseconds(25)).WaitAsync(Guard));
        Assert.AreEqual("Wallpaper player window readiness timed out.", error.Message);
        Assert.IsFalse(readiness.TrySetHandle(Window));
    }

    [TestMethod]
    public async Task CancellationWhileWaitingRejectsLateHandle()
    {
        var readiness = new PlayerWindowReadiness();
        using var cancellation = new CancellationTokenSource();
        var wait = readiness.WaitAsync(Guard, cancellation.Token);
        cancellation.Cancel();
        // Async task cancellation may surface as TaskCanceledException, a subtype.
        try
        {
            await wait.WaitAsync(Guard);
            Assert.Fail("Expected cancellation.");
        }
        catch (OperationCanceledException error)
        {
            Assert.AreEqual(cancellation.Token, error.CancellationToken);
        }
        Assert.IsTrue(wait.IsCanceled);
        Assert.IsFalse(readiness.TrySetHandle(Window));
    }

    [TestMethod]
    public async Task EmptyHandleFailsReadiness()
    {
        var readiness = new PlayerWindowReadiness();
        Assert.IsTrue(readiness.TrySetHandle(IntPtr.Zero));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => readiness.WaitAsync(Guard).WaitAsync(Guard));
        Assert.IsFalse(readiness.IsReady);
        Assert.IsFalse(readiness.TrySetHandle(Window));
    }

    [TestMethod]
    public async Task FirstHandleCannotBeOverwrittenByDuplicateOrExit()
    {
        var readiness = new PlayerWindowReadiness();
        Assert.IsTrue(readiness.TrySetHandle(Window));
        Assert.IsFalse(readiness.TrySetHandle(new IntPtr(456)));
        Assert.IsFalse(readiness.TryFail(new InvalidOperationException("Synthetic exit.")));
        await readiness.WaitAsync(Guard).WaitAsync(Guard);
        Assert.AreEqual(Window, readiness.Handle);
    }

    [TestMethod]
    public async Task CompetingSignalsHaveExactlyOneWinner()
    {
        var readiness = new PlayerWindowReadiness();
        var ready = Task.Run(() => readiness.TrySetHandle(Window));
        var failed = Task.Run(() => readiness.TryFail(new InvalidOperationException("Synthetic exit.")));
        await Task.WhenAll(ready, failed).WaitAsync(Guard);
        Assert.AreNotEqual(ready.Result, failed.Result);
        if (ready.Result)
        {
            await readiness.WaitAsync(Guard).WaitAsync(Guard);
            Assert.AreEqual(Window, readiness.Handle);
        }
        else
        {
            await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => readiness.WaitAsync(Guard).WaitAsync(Guard));
            Assert.AreEqual(IntPtr.Zero, readiness.Handle);
        }
    }

    [TestMethod]
    public async Task InfiniteTimeoutIsRejected()
    {
        var readiness = new PlayerWindowReadiness();
        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => readiness.WaitAsync(Timeout.InfiniteTimeSpan));
        Assert.IsFalse(readiness.IsCompleted);
    }

    [TestMethod]
    public async Task BrowserHandlesArePublishedTogetherAndCannotBeReplaced()
    {
        var readiness = new PlayerWindowReadiness();
        var input = new IntPtr(456);
        var wait = readiness.WaitAsync(Guard);
        Assert.IsTrue(readiness.TrySetHandles(Window, input));
        await wait.WaitAsync(Guard);
        Assert.AreEqual(Window, readiness.Handle);
        Assert.AreEqual(input, readiness.InputHandle);
        Assert.IsFalse(readiness.TrySetHandles(new IntPtr(789), new IntPtr(987)));
        Assert.AreEqual(Window, readiness.Handle);
        Assert.AreEqual(input, readiness.InputHandle);
    }

    [TestMethod]
    public async Task BrowserMissingInputHandleRejectsBothHandles()
    {
        var readiness = new PlayerWindowReadiness();
        Assert.IsTrue(readiness.TrySetHandles(Window, IntPtr.Zero));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => readiness.WaitAsync(Guard).WaitAsync(Guard));
        Assert.AreEqual(IntPtr.Zero, readiness.Handle);
        Assert.AreEqual(IntPtr.Zero, readiness.InputHandle);
        Assert.IsFalse(readiness.TrySetHandles(Window, new IntPtr(456)));
    }

    [TestMethod]
    public async Task BrowserMissingWindowHandleRejectsBothHandles()
    {
        var readiness = new PlayerWindowReadiness();
        Assert.IsTrue(readiness.TrySetHandles(IntPtr.Zero, new IntPtr(456)));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => readiness.WaitAsync(Guard).WaitAsync(Guard));
        Assert.AreEqual(IntPtr.Zero, readiness.Handle);
        Assert.AreEqual(IntPtr.Zero, readiness.InputHandle);
    }

    [TestMethod]
    public async Task BrowserLateDiscoveryCannotPublishHandlesAfterTimeout()
    {
        var readiness = new PlayerWindowReadiness();
        await Assert.ThrowsExactlyAsync<TimeoutException>(() => readiness.WaitAsync(TimeSpan.Zero).WaitAsync(Guard));
        Assert.IsFalse(readiness.TrySetHandles(Window, new IntPtr(456)));
        Assert.AreEqual(IntPtr.Zero, readiness.Handle);
        Assert.AreEqual(IntPtr.Zero, readiness.InputHandle);
    }
    [TestMethod]
    public async Task InjectedWindowDeadlineRejectsLateHandles()
    {
        var clock = new ManualDeadlineClock(Guard);
        var readiness = new PlayerWindowReadiness();
        var wait = readiness.WaitAsync(Guard, clock: clock);
        Assert.IsFalse(wait.IsCompleted);
        clock.Timer.Fire();
        await Assert.ThrowsExactlyAsync<TimeoutException>(() => wait.WaitAsync(Guard));
        Assert.IsTrue(clock.Timer.IsDisposed);
        Assert.IsFalse(readiness.TrySetHandle(Window));
    }

    [TestMethod]
    public async Task ReadyWindowRetiresInjectedDeadline()
    {
        var clock = new ManualDeadlineClock(Guard);
        var readiness = new PlayerWindowReadiness();
        var wait = readiness.WaitAsync(Guard, clock: clock);
        Assert.IsTrue(readiness.TrySetHandle(Window));
        await wait.WaitAsync(Guard);
        Assert.IsTrue(clock.Timer.IsDisposed);
        clock.Timer.Fire();
        Assert.AreEqual(Window, readiness.Handle);
    }

    [TestMethod]
    public async Task AlreadyCanceledZeroBudgetDoesNotAllocateDeadline()
    {
        var clock = new ManualDeadlineClock(TimeSpan.Zero);
        var readiness = new PlayerWindowReadiness();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        try
        {
            await readiness.WaitAsync(TimeSpan.Zero, cancellation.Token, clock).WaitAsync(Guard);
            Assert.Fail("Expected cancellation.");
        }
        catch (OperationCanceledException error)
        {
            Assert.AreEqual(cancellation.Token, error.CancellationToken);
        }
        Assert.IsFalse(clock.HasTimer);
        Assert.IsFalse(readiness.TrySetHandle(Window));
    }

}
