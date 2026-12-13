using Lively.Common.Extensions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class ProcessWindowStartupTests
{
    private static readonly IntPtr Window = new(123);
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(5);

    private sealed class FakeClock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => ticks;
        public void Advance(int milliseconds) => ticks += milliseconds;
        public Task Delay(int milliseconds, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Advance(milliseconds);
            return Task.CompletedTask;
        }
    }

    [TestMethod]
    public async Task ZeroBudgetDoesNotCallNativeWaitOrSearch()
    {
        var clock = new FakeClock();
        var result = await ProcessWindowStartup.WaitAsync(0, () => false,
            _ => throw new InvalidOperationException("Unexpected idle wait."),
            () => throw new InvalidOperationException("Unexpected search."), null,
            default, clock, clock.Delay).WaitAsync(Guard);
        Assert.AreEqual(IntPtr.Zero, result);
    }

    [TestMethod]
    public async Task NeverIdleStopsAtDeadlineWithFiniteSlices()
    {
        var clock = new FakeClock();
        var slices = new List<int>();
        var result = await ProcessWindowStartup.WaitAsync(125, () => false,
            ms => { slices.Add(ms); clock.Advance(ms); return false; },
            () => throw new InvalidOperationException("Unexpected search."), null,
            default, clock, clock.Delay).WaitAsync(Guard);
        Assert.AreEqual(IntPtr.Zero, result);
        Assert.IsTrue(slices.Count > 1);
        Assert.IsTrue(slices.All(ms => ms > 0 && ms <= 50));
        Assert.AreEqual(125L, clock.GetTimestamp());
    }

    [TestMethod]
    public async Task IdleAndSearchShareOneBudget()
    {
        var clock = new FakeClock();
        var calls = 0;
        var result = await ProcessWindowStartup.WaitAsync(100, () => false,
            ms => { clock.Advance(ms); return true; },
            () => { calls++; return IntPtr.Zero; }, null,
            default, clock, clock.Delay).WaitAsync(Guard);
        Assert.AreEqual(IntPtr.Zero, result);
        Assert.IsTrue(calls > 0);
        Assert.AreEqual(100L, clock.GetTimestamp());
    }

    [TestMethod]
    public async Task ValidWindowBeforeDeadlineIsReturned()
    {
        var clock = new FakeClock();
        var calls = 0;
        var result = await ProcessWindowStartup.WaitAsync(100, () => false,
            _ => true, () => ++calls == 1 ? IntPtr.Zero : Window, null,
            default, clock, clock.Delay).WaitAsync(Guard);
        Assert.AreEqual(Window, result);
        Assert.AreEqual(2, calls);
    }

    [TestMethod]
    public async Task ExitDuringIdlePreventsWindowSearch()
    {
        var clock = new FakeClock();
        var exited = false;
        var result = await ProcessWindowStartup.WaitAsync(100, () => exited,
            _ => { exited = true; return true; },
            () => throw new InvalidOperationException("Unexpected search."), null,
            default, clock, clock.Delay).WaitAsync(Guard);
        Assert.AreEqual(IntPtr.Zero, result);
    }

    [TestMethod]
    public async Task CancellationDuringIdleIsNotSwallowed()
    {
        var clock = new FakeClock();
        using var cancel = new CancellationTokenSource();
        try
        {
            await ProcessWindowStartup.WaitAsync(100, () => false,
                _ => { cancel.Cancel(); return true; },
                () => throw new InvalidOperationException("Unexpected search."), null,
                cancel.Token, clock, clock.Delay).WaitAsync(Guard);
            Assert.Fail("Expected cancellation.");
        }
        catch (OperationCanceledException error)
        {
            Assert.AreEqual(cancel.Token, error.CancellationToken);
        }
    }

    [TestMethod]
    public async Task DialogReceivesRemainingBudgetAndTriggersOneNewSearch()
    {
        var clock = new FakeClock();
        var searches = 0;
        var dialogs = 0;
        var nextWindow = new IntPtr(456);
        var result = await ProcessWindowStartup.WaitAsync(100, () => false,
            ms => { clock.Advance(ms); return true; },
            () => ++searches == 1 ? Window : nextWindow,
            (handle, remaining) =>
            {
                dialogs++;
                Assert.AreEqual(Window, handle);
                Assert.AreEqual(50, remaining);
                clock.Advance(20);
                return true;
            }, default, clock, clock.Delay).WaitAsync(Guard);
        Assert.AreEqual(nextWindow, result);
        Assert.AreEqual(2, searches);
        Assert.AreEqual(1, dialogs);
    }

    [TestMethod]
    public async Task LateWindowIsNotPublished()
    {
        var clock = new FakeClock();
        var result = await ProcessWindowStartup.WaitAsync(100, () => false, _ => true,
            () => { clock.Advance(100); return Window; }, null,
            default, clock, clock.Delay).WaitAsync(Guard);
        Assert.AreEqual(IntPtr.Zero, result);
    }

    [TestMethod]
    public async Task ExitDuringSearchRejectsDiscoveredWindow()
    {
        var clock = new FakeClock();
        var exited = false;
        var result = await ProcessWindowStartup.WaitAsync(100, () => exited, _ => true,
            () => { exited = true; return Window; }, null,
            default, clock, clock.Delay).WaitAsync(Guard);
        Assert.AreEqual(IntPtr.Zero, result);
    }
}
