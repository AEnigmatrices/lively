using Lively.Core.Wallpapers;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class PlayerOutputRequestTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    [TestMethod]
    public async Task MatchingOutputCompletesAndDetachesOnce()
    {
        var request = new PlayerOutputRequest(line => line == "match");
        var stopped = new TaskCompletionSource();
        int attached = 0, detached = 0;
        await request.RunAsync(() => attached++, () => detached++,
            () => { request.Observe(""); request.Observe("unrelated"); request.Observe("match"); },
            stopped.Task, Guard).WaitAsync(Guard);
        Assert.AreEqual(1, attached);
        Assert.AreEqual(1, detached);
        request.Observe(null);
    }

    [TestMethod]
    public async Task EofFailsAndDetaches()
    {
        var request = new PlayerOutputRequest(_ => false);
        var stopped = new TaskCompletionSource();
        int detached = 0;
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            request.RunAsync(() => { }, () => detached++, () => request.Observe(null),
                stopped.Task, Guard));
        Assert.AreEqual(1, detached);
    }

    [TestMethod]
    public async Task MatchingFailureIsPreservedAndDetaches()
    {
        var expected = new InvalidOperationException("Screenshot failed.");
        var request = new PlayerOutputRequest(_ => throw expected);
        int detached = 0;
        var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            request.RunAsync(() => { }, () => detached++, () => request.Observe("error"),
                new TaskCompletionSource().Task, Guard));
        Assert.AreSame(expected, error);
        Assert.AreEqual(1, detached);
    }

    [TestMethod]
    public async Task StopWhilePendingDetachesAndRejectsLateOutput()
    {
        int matches = 0, detached = 0;
        var request = new PlayerOutputRequest(_ => { matches++; return true; });
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var running = request.RunAsync(() => { }, () => detached++,
            () => entered.TrySetResult(), stopped.Task, Guard);
        await entered.Task.WaitAsync(Guard);
        stopped.TrySetResult();
        try { await running.WaitAsync(Guard); Assert.Fail("Expected stop."); }
        catch (OperationCanceledException) { }
        request.Observe("late");
        Assert.AreEqual(0, matches);
        Assert.AreEqual(1, detached);
    }

    [TestMethod]
    public async Task BlockedSendCannotPreventDeadlineAndDetachment()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var request = new PlayerOutputRequest(_ => false);
        int detached = 0;
        try
        {
            await Assert.ThrowsExactlyAsync<TimeoutException>(() =>
                request.RunAsync(() => { }, () => detached++, () =>
                {
                    release.Task.GetAwaiter().GetResult();
                }, new TaskCompletionSource().Task, TimeSpan.FromMilliseconds(100)).WaitAsync(Guard));
            Assert.AreEqual(1, detached);
        }
        finally
        {
            release.TrySetResult();
        }
    }

    [TestMethod]
    public async Task SendFailureDetaches()
    {
        var request = new PlayerOutputRequest(_ => false);
        int detached = 0;
        var failure = new InvalidOperationException("Send failed.");
        var observed = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            request.RunAsync(() => { }, () => detached++, () => throw failure,
                new TaskCompletionSource().Task, Guard));
        Assert.AreSame(failure, observed);
        Assert.AreEqual(1, detached);
    }

    [TestMethod]
    public async Task ContentWaitStopsEvenWithoutReadiness()
    {
        var ready = new TaskCompletionSource();
        var stopped = new TaskCompletionSource();
        var waiting = PlayerOutputRequest.WaitUntilReadyAsync(ready.Task, stopped.Task, Guard);
        stopped.TrySetResult();
        try { await waiting.WaitAsync(Guard); Assert.Fail("Expected stop."); }
        catch (OperationCanceledException) { }
        Assert.IsFalse(ready.Task.IsCompleted);
    }
    [TestMethod]
    public async Task InjectedOutputDeadlineDetachesWhileActualSendIsBlocked()
    {
        var clock = new ManualDeadlineClock(Guard);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var request = new PlayerOutputRequest(_ => false);
        int detached = 0;
        var running = request.RunAsync(() => { }, () => detached++, () =>
        {
            entered.TrySetResult();
            try { release.Task.GetAwaiter().GetResult(); }
            finally { finished.TrySetResult(); }
        }, new TaskCompletionSource().Task, Guard, clock);
        try
        {
            await entered.Task.WaitAsync(Guard);
            clock.Timer.Fire();
            await Assert.ThrowsExactlyAsync<TimeoutException>(() => running.WaitAsync(Guard));
            Assert.AreEqual(1, detached);
            Assert.IsTrue(clock.Timer.IsDisposed);
            Assert.IsFalse(finished.Task.IsCompleted);
        }
        finally
        {
            release.TrySetResult();
            await finished.Task.WaitAsync(Guard);
        }
    }

    [TestMethod]
    public async Task ContentStopRetiresInjectedDeadlineWithoutReadiness()
    {
        var clock = new ManualDeadlineClock(Guard);
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var waiting = PlayerOutputRequest.WaitUntilReadyAsync(ready.Task, stopped.Task, Guard, clock);
        Assert.IsFalse(waiting.IsCompleted);
        stopped.TrySetResult();
        try
        {
            await waiting.WaitAsync(Guard);
            Assert.Fail("Expected stop.");
        }
        catch (OperationCanceledException) { }
        Assert.IsTrue(clock.Timer.IsDisposed);
        Assert.IsFalse(ready.Task.IsCompleted);
        clock.Timer.Fire();
    }

    [TestMethod]
    public async Task TimedOutRequestRetainsActualSendUntilApplicationDrain()
    {
        var tracker = new PlayerInputReleaseTracker();
        var input = new PlayerInputStream(_ => { }) { ReleaseTracker = tracker };
        var clock = new ManualDeadlineClock(Guard);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var request = new PlayerOutputRequest(_ => false);
        int detached = 0;
        var running = request.RunAsync(() => { }, () => detached++, () =>
        {
            entered.TrySetResult();
            release.Task.GetAwaiter().GetResult();
        }, new TaskCompletionSource().Task, Guard, clock, input.OutputSends);
        try
        {
            await entered.Task.WaitAsync(Guard);
            clock.Timer.Fire();
            await Assert.ThrowsExactlyAsync<TimeoutException>(() => running.WaitAsync(Guard));
            Assert.AreEqual(1, detached);
            var drain = tracker.DrainAsync();
            Assert.IsFalse(drain.IsCompleted);
            release.TrySetResult();
            await drain.WaitAsync(Guard);
        }
        finally
        {
            release.TrySetResult();
            await tracker.DrainAsync().WaitAsync(Guard);
        }
    }

    [TestMethod]
    public async Task SealedLifetimeRejectsRequestBeforeSubscription()
    {
        var lifetime = new PlayerOutputSendLifetime();
        await lifetime.SealAsync().WaitAsync(Guard);
        int calls = 0;
        var request = new PlayerOutputRequest(_ => false);
        try
        {
            await request.RunAsync(() => calls++, () => calls++, () => calls++,
                new TaskCompletionSource().Task, Guard, lifetime: lifetime).WaitAsync(Guard);
            Assert.Fail("Expected sealed admission.");
        }
        catch (OperationCanceledException) { }
        Assert.AreEqual(0, calls);
    }

    [TestMethod]
    public async Task MatchingResponseDoesNotReleaseBlockedSendWorker()
    {
        var lifetime = new PlayerOutputSendLifetime();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var request = new PlayerOutputRequest(line => line == "match");
        var running = request.RunAsync(() => { }, () => { }, () =>
        {
            request.Observe("match");
            release.Task.GetAwaiter().GetResult();
        }, new TaskCompletionSource().Task, Guard, lifetime: lifetime);
        try
        {
            await running.WaitAsync(Guard);
            var drain = lifetime.SealAsync();
            Assert.IsFalse(drain.IsCompleted);
            release.TrySetResult();
            await drain.WaitAsync(Guard);
        }
        finally
        {
            release.TrySetResult();
            await lifetime.SealAsync().WaitAsync(Guard);
        }
    }

    [TestMethod]
    public async Task ReservationIncludesHandlerDetachmentEvenAfterSendCompletes()
    {
        var lifetime = new PlayerOutputSendLifetime();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var request = new PlayerOutputRequest(line => line == "match");
        var running = Task.Run(() => request.RunAsync(() => { }, () =>
        {
            entered.TrySetResult();
            release.Task.GetAwaiter().GetResult();
        }, () => request.Observe("match"), new TaskCompletionSource().Task,
            Guard, lifetime: lifetime));
        try
        {
            await entered.Task.WaitAsync(Guard);
            var drain = lifetime.SealAsync();
            Assert.IsFalse(drain.IsCompleted);
            release.TrySetResult();
            await running.WaitAsync(Guard);
            await drain.WaitAsync(Guard);
        }
        finally
        {
            release.TrySetResult();
            await lifetime.SealAsync().WaitAsync(Guard);
        }
    }

    [TestMethod]
    public async Task RequestSendFailureDoesNotStrandLifetime()
    {
        var lifetime = new PlayerOutputSendLifetime();
        var failure = new IOException("Synthetic send failure.");
        var request = new PlayerOutputRequest(_ => false);
        Assert.AreSame(failure, await Assert.ThrowsExactlyAsync<IOException>(() =>
            request.RunAsync(() => { }, () => { }, () => throw failure,
                new TaskCompletionSource().Task, Guard, lifetime: lifetime).WaitAsync(Guard)));
        await lifetime.SealAsync().WaitAsync(Guard);
    }

}
