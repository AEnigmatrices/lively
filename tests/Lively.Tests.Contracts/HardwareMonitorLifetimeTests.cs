using Lively.Common.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class HardwareMonitorLifetimeTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private sealed class Clock : TimeProvider
    {
        internal readonly TaskCompletionSource<ManualDeadlineClock.OneShot> Created =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override long GetTimestamp() => 0;
        public override ITimer CreateTimer(TimerCallback callback, object? state,
            TimeSpan dueTime, TimeSpan period)
        {
            Assert.AreEqual(Interval, dueTime);
            Assert.AreEqual(Timeout.InfiniteTimeSpan, period);
            var timer = new ManualDeadlineClock.OneShot(callback, state);
            Created.TrySetResult(timer);
            return timer;
        }
    }

    [TestMethod]
    public async Task FailedSampleWaitsBeforeRetryAndStopCancelsDelay()
    {
        var clock = new Clock();
        var failure = new IOException("Synthetic counter failure.");
        var reported = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0, releases = 0;
        var lifetime = new HardwareMonitorLifetime(async token =>
        {
            if (Interlocked.Increment(ref calls) == 1)
                throw failure;
            second.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
        }, () => releases++, error => reported.TrySetResult(error), Interval, clock);
        lifetime.Start();
        try
        {
            var timer = await clock.Created.Task.WaitAsync(Guard);
            Assert.AreSame(failure, await reported.Task.WaitAsync(Guard));
            Assert.AreEqual(1, Volatile.Read(ref calls));
            timer.Fire();
            await second.Task.WaitAsync(Guard);
        }
        finally { await lifetime.StopAsync().WaitAsync(Guard); }
        Assert.AreEqual(2, calls);
        Assert.AreEqual(1, releases);
    }

    [TestMethod]
    public async Task StopWhileSamplingRetainsCountersUntilActualSampleFinishes()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int releases = 0;
        var lifetime = new HardwareMonitorLifetime(async _ =>
        {
            entered.TrySetResult();
            await release.Task;
        }, () => releases++, _ => { }, Interval);
        lifetime.Start();
        try
        {
            await entered.Task.WaitAsync(Guard);
            var stop = lifetime.StopAsync();
            Assert.AreSame(stop, lifetime.StopAsync());
            Assert.IsFalse(stop.IsCompleted);
            Assert.AreEqual(0, releases);
            release.TrySetResult();
            await stop.WaitAsync(Guard);
        }
        finally
        {
            release.TrySetResult();
            await lifetime.StopAsync().WaitAsync(Guard);
        }
        Assert.AreEqual(1, releases);
        Assert.ThrowsExactly<InvalidOperationException>(() => lifetime.Start());
    }

    [TestMethod]
    public async Task StopBeforeStartReleasesOnceAndSealsAdmission()
    {
        int calls = 0, releases = 0;
        var lifetime = new HardwareMonitorLifetime(_ =>
        {
            calls++;
            return Task.CompletedTask;
        }, () => releases++, _ => { }, Interval);
        var stopped = lifetime.StopAsync();
        await stopped.WaitAsync(Guard);
        Assert.AreSame(stopped, lifetime.StopAsync());
        Assert.ThrowsExactly<InvalidOperationException>(() => lifetime.Start());
        Assert.AreEqual(0, calls);
        Assert.AreEqual(1, releases);
    }

    [TestMethod]
    public async Task StopDuringDelayRetiresTimerWithoutAnotherSample()
    {
        var clock = new Clock();
        int calls = 0, releases = 0;
        var lifetime = new HardwareMonitorLifetime(_ =>
        {
            calls++;
            return Task.CompletedTask;
        }, () => releases++, _ => { }, Interval, clock);
        lifetime.Start();
        try
        {
            var timer = await clock.Created.Task.WaitAsync(Guard);
            await lifetime.StopAsync().WaitAsync(Guard);
            Assert.IsTrue(timer.IsDisposed);
            timer.Fire();
        }
        finally { await lifetime.StopAsync().WaitAsync(Guard); }
        Assert.AreEqual(1, calls);
        Assert.AreEqual(1, releases);
    }

    [TestMethod]
    public async Task ReporterFailureDoesNotStrandCleanup()
    {
        var clock = new Clock();
        int releases = 0;
        var lifetime = new HardwareMonitorLifetime(_ => throw new IOException("Synthetic failure."),
            () => releases++, _ => throw new InvalidOperationException("Synthetic reporting failure."), Interval, clock);
        lifetime.Start();
        try { await clock.Created.Task.WaitAsync(Guard); }
        finally { await lifetime.StopAsync().WaitAsync(Guard); }
        Assert.AreEqual(1, releases);
    }
}
