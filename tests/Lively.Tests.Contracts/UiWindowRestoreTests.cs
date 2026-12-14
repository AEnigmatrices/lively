using Lively.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class UiWindowRestoreTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => ticks;
        public Task Delay(TimeSpan duration)
        {
            ticks += (long)duration.TotalMilliseconds;
            return Task.CompletedTask;
        }
    }

    [TestMethod]
    public async Task ReadyWindowCompletesWithoutWaiting()
    {
        var clock = new Clock();
        int calls = 0;
        await UiWindowRestore.RunAsync(final =>
        {
            Assert.IsFalse(final);
            calls++;
            return true;
        }, TimeSpan.FromSeconds(5), clock,
            duration => throw new InvalidOperationException("Unexpected delay.")).WaitAsync(Guard);
        Assert.AreEqual(1, calls);
    }

    [TestMethod]
    public async Task DelaysAreBoundedAndDeadlineGetsOneFinalSample()
    {
        var clock = new Clock();
        var samples = new List<bool>();
        var delays = new List<TimeSpan>();
        await UiWindowRestore.RunAsync(final =>
        {
            samples.Add(final);
            return false;
        }, TimeSpan.FromMilliseconds(61), clock, duration =>
        {
            delays.Add(duration);
            return clock.Delay(duration);
        }).WaitAsync(Guard);
        CollectionAssert.AreEqual(new[] { false, false, false, true }, samples);
        CollectionAssert.AreEqual(new[] { 25d, 25d, 11d }, delays.Select(x => x.TotalMilliseconds).ToArray());
        Assert.AreEqual(61L, clock.GetTimestamp());
    }

    [TestMethod]
    public async Task RetirementDuringDelayStopsFurtherPlacement()
    {
        var clock = new Clock();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var current = new object();
        var original = current;
        int samples = 0, placements = 0;
        var task = UiWindowRestore.RunAsync(final =>
        {
            samples++;
            if (!ReferenceEquals(current, original))
                return true;
            if (samples == 1)
                return false;
            placements++;
            return true;
        }, TimeSpan.FromSeconds(5), clock, async duration =>
        {
            entered.TrySetResult();
            await release.Task;
            await clock.Delay(duration);
        });
        try
        {
            await entered.Task.WaitAsync(Guard);
            Assert.IsFalse(task.IsCompleted);
            current = new object();
            release.TrySetResult();
            await task.WaitAsync(Guard);
            Assert.AreEqual(2, samples);
            Assert.AreEqual(0, placements);
        }
        finally { release.TrySetResult(); }
    }

    [TestMethod]
    public async Task ZeroBudgetMakesOnlyFinalBestEffortSample()
    {
        var samples = new List<bool>();
        await UiWindowRestore.RunAsync(final =>
        {
            samples.Add(final);
            return false;
        }, TimeSpan.Zero, new Clock(),
            duration => throw new InvalidOperationException("Unexpected delay.")).WaitAsync(Guard);
        CollectionAssert.AreEqual(new[] { true }, samples);
    }
}
