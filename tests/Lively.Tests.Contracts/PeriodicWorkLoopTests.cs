using Lively.Core;
using Lively.Core.Watchdog;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class PeriodicWorkLoopTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Period = TimeSpan.FromSeconds(30);

    // Controlled timer source, not a general-purpose fake clock. It exercises
    // the actual framework PeriodicTimer without elapsed wall-clock sleeps.
    private sealed class ManualTimer(TimerCallback callback, object? state) : ITimer
    {
        private int disposed;
        internal bool IsDisposed => Volatile.Read(ref disposed) != 0;
        internal void Fire()
        {
            if (!IsDisposed)
                callback(state);
        }
        public bool Change(TimeSpan dueTime, TimeSpan period) => !IsDisposed;
        public void Dispose() => Interlocked.Exchange(ref disposed, 1);
        public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
    }

    private sealed class ManualClock(TimeSpan? expectedPeriod = null) : TimeProvider
    {
        private readonly List<ManualTimer> timers = new();
        internal ManualTimer Latest => timers[^1];
        internal int Count => timers.Count;
        public override ITimer CreateTimer(TimerCallback callback, object? state,
            TimeSpan dueTime, TimeSpan period)
        {
            Assert.AreEqual(expectedPeriod ?? Period, dueTime);
            Assert.AreEqual(expectedPeriod ?? Period, period);
            var timer = new ManualTimer(callback, state);
            timers.Add(timer);
            return timer;
        }
    }

    [TestMethod]
    public async Task MissedTicksCoalesceWithoutOverlappingWork()
    {
        var clock = new ManualClock();
        var firstEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseSecond = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        var loop = new PeriodicWorkLoop<int>(Period, async (settings, current) =>
        {
            int n = Interlocked.Increment(ref calls);
            if (n == 1)
            {
                firstEntered.TrySetResult();
                await releaseFirst.Task;
            }
            else
            {
                secondEntered.TrySetResult();
                await releaseSecond.Task;
            }
        }, error => Assert.Fail(error.ToString()), clock);
        try
        {
            Assert.IsTrue(loop.Start(1));
            Assert.IsFalse(loop.Start(1));
            Assert.AreEqual(1, clock.Count);
            clock.Latest.Fire();
            await firstEntered.Task.WaitAsync(Guard);
            for (int i = 0; i < 10; i++)
                clock.Latest.Fire();
            Assert.AreEqual(1, Volatile.Read(ref calls));
            releaseFirst.TrySetResult();
            await secondEntered.Task.WaitAsync(Guard);
            Assert.AreEqual(2, Volatile.Read(ref calls));
            var drain = loop.SealAsync();
            Assert.IsFalse(drain.IsCompleted);
            Assert.IsTrue(clock.Latest.IsDisposed);
            Assert.IsFalse(loop.Start(2));
            releaseSecond.TrySetResult();
            await drain.WaitAsync(Guard);
            Assert.AreEqual(2, calls);
        }
        finally
        {
            releaseFirst.TrySetResult();
            releaseSecond.TrySetResult();
            await loop.SealAsync().WaitAsync(Guard);
        }
    }

    [TestMethod]
    public async Task StopAndRestartRetireOldSampleAndSerializeNewGeneration()
    {
        var clock = new ManualClock();
        var firstEntered = new TaskCompletionSource<Func<bool>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondEntered = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        var loop = new PeriodicWorkLoop<int>(Period, async (settings, current) =>
        {
            Interlocked.Increment(ref calls);
            if (settings == 1)
            {
                firstEntered.TrySetResult(current);
                await releaseFirst.Task;
            }
            else
                secondEntered.TrySetResult(settings);
        }, error => Assert.Fail(error.ToString()), clock);
        try
        {
            Assert.IsTrue(loop.Start(1));
            var retired = clock.Latest;
            retired.Fire();
            var isCurrent = await firstEntered.Task.WaitAsync(Guard);
            Assert.IsTrue(isCurrent());
            Assert.IsTrue(loop.Stop());
            Assert.IsFalse(isCurrent());
            Assert.IsTrue(retired.IsDisposed);
            Assert.IsTrue(loop.Start(2));
            clock.Latest.Fire();
            retired.Fire();
            Assert.AreEqual(1, Volatile.Read(ref calls));
            releaseFirst.TrySetResult();
            Assert.AreEqual(2, await secondEntered.Task.WaitAsync(Guard));
        }
        finally
        {
            releaseFirst.TrySetResult();
            await loop.SealAsync().WaitAsync(Guard);
        }
        Assert.AreEqual(2, calls);
    }

    [TestMethod]
    public async Task ReportedWorkFailureDoesNotTerminatePeriodicConsumer()
    {
        var clock = new ManualClock();
        var failure = new InvalidOperationException("Synthetic idle failure.");
        var reported = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        var loop = new PeriodicWorkLoop<int>(Period, (settings, current) =>
        {
            if (Interlocked.Increment(ref calls) == 1)
                throw failure;
            secondEntered.TrySetResult();
            return Task.CompletedTask;
        }, error => reported.TrySetResult(error), clock);
        try
        {
            Assert.IsTrue(loop.Start(1));
            clock.Latest.Fire();
            Assert.AreSame(failure, await reported.Task.WaitAsync(Guard));
            clock.Latest.Fire();
            await secondEntered.Task.WaitAsync(Guard);
        }
        finally { await loop.SealAsync().WaitAsync(Guard); }
        Assert.AreEqual(2, calls);
    }

    [TestMethod]
    public async Task SealWithoutStartDoesNotAllocateOrAdmitWork()
    {
        var clock = new ManualClock();
        var loop = new PeriodicWorkLoop<int>(Period, (settings, current) =>
            throw new InvalidOperationException("Unexpected work."), error => Assert.Fail(error.ToString()), clock);
        Assert.IsFalse(loop.Stop());
        await loop.SealAsync().WaitAsync(Guard);
        Assert.IsFalse(loop.Start(1));
        Assert.AreEqual(0, clock.Count);
    }

    [TestMethod]
    public void WatchdogRecoverySkipsBusyOwnershipGate()
    {
        var gate = new object();
        int calls = 0;
        lock (gate)
        {
            Assert.IsFalse(Task.Run(() => WatchdogRecoverySchedule.TryRecover(gate,
                () => true, () => true, () => Interlocked.Increment(ref calls)))
                .WaitAsync(Guard).GetAwaiter().GetResult());
        }
        Assert.AreEqual(0, calls);
    }

    [TestMethod]
    public void WatchdogRecoveryRechecksEligibilityUnderOwnershipGate()
    {
        var gate = new object();
        int calls = 0;
        Assert.IsFalse(WatchdogRecoverySchedule.TryRecover(gate, () => false,
            () => throw new InvalidOperationException("Retired sample."), () => calls++));
        Assert.IsFalse(WatchdogRecoverySchedule.TryRecover(gate, () => true,
            () => false, () => calls++));
        Assert.IsTrue(WatchdogRecoverySchedule.TryRecover(gate, () => Monitor.IsEntered(gate),
            () => Monitor.IsEntered(gate), () => calls++));
        Assert.AreEqual(1, calls);
    }

    [TestMethod]
    public async Task WatchdogRecoveryTracksRegistrationsWithoutResettingExistingTimer()
    {
        var clock = new ManualClock(TimeSpan.FromSeconds(5));
        var schedule = new WatchdogRecoverySchedule(new object(), () => false,
            () => Assert.Fail("No registration eligibility."), error => Assert.Fail(error.ToString()), clock);
        try
        {
            schedule.SetRequired(false);
            Assert.AreEqual(0, clock.Count);
            schedule.SetRequired(true);
            var first = clock.Latest;
            schedule.SetRequired(true);
            Assert.AreEqual(1, clock.Count);
            schedule.SetRequired(false);
            Assert.IsTrue(first.IsDisposed);
            schedule.SetRequired(true);
            Assert.AreEqual(2, clock.Count);
            Assert.AreNotSame(first, clock.Latest);
            await schedule.SealAsync().WaitAsync(Guard);
            Assert.IsTrue(clock.Latest.IsDisposed);
            schedule.SetRequired(true);
            Assert.AreEqual(2, clock.Count);
        }
        finally { await schedule.SealAsync().WaitAsync(Guard); }
    }

    [TestMethod]
    public async Task WatchdogSealJoinsAdmittedRecoveryWithoutTakingOwnershipGate()
    {
        var gate = new object();
        var clock = new ManualClock(TimeSpan.FromSeconds(5));
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        var schedule = new WatchdogRecoverySchedule(gate, () => true, () =>
        {
            Interlocked.Increment(ref calls);
            entered.TrySetResult();
            release.Task.GetAwaiter().GetResult();
        }, error => Assert.Fail(error.ToString()), clock);
        try
        {
            lock (gate)
                schedule.SetRequired(true);
            clock.Latest.Fire();
            await entered.Task.WaitAsync(Guard);
            for (int i = 0; i < 5; i++)
                clock.Latest.Fire();
            var drain = await Task.Factory.StartNew(() => schedule.SealAsync()).WaitAsync(Guard);
            Assert.IsFalse(drain.IsCompleted);
            Assert.IsTrue(clock.Latest.IsDisposed);
            Assert.AreEqual(1, Volatile.Read(ref calls));
            release.TrySetResult();
            await drain.WaitAsync(Guard);
            lock (gate)
                schedule.SetRequired(true);
            Assert.AreEqual(1, clock.Count);
            Assert.AreEqual(1, calls);
        }
        finally
        {
            release.TrySetResult();
            await schedule.SealAsync().WaitAsync(Guard);
        }
    }
}
