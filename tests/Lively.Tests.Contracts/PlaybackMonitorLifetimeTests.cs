using Lively.Core.Suspend;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class PlaybackMonitorLifetimeTests
{
    [TestMethod]
    public void NestedDeferralsResumeOnlyAfterLastLeaseAndDuplicateDisposeIsHarmless()
    {
        var calls = new List<string>();
        var monitor = new PlaybackMonitorLifetime(() => calls.Add("start"), () => calls.Add("stop"));
        monitor.Start();
        monitor.Start();
        var first = monitor.Defer(() => calls.Add("play"));
        var second = monitor.Defer(() => calls.Add("play"));
        Assert.IsFalse(monitor.TryBeginTick());
        first.Dispose();
        first.Dispose();
        CollectionAssert.AreEqual(new[] { "start", "stop", "play", "play" }, calls);
        second.Dispose();
        CollectionAssert.AreEqual(new[] { "start", "stop", "play", "play", "start" }, calls);
    }

    [TestMethod]
    public void ExplicitStopDuringDeferralDoesNotRestartTimer()
    {
        int starts = 0, stops = 0;
        var monitor = new PlaybackMonitorLifetime(() => starts++, () => stops++);
        monitor.Start();
        var lease = monitor.Defer(() => { });
        monitor.Stop();
        lease.Dispose();
        Assert.AreEqual(1, starts);
        Assert.AreEqual(1, stops);
        Assert.IsFalse(monitor.TryBeginTick());
        monitor.Start();
        Assert.AreEqual(2, starts);
    }

    [TestMethod]
    public void StartDuringDeferralWaitsForLeaseRelease()
    {
        int starts = 0;
        var monitor = new PlaybackMonitorLifetime(() => starts++, () => { });
        var lease = monitor.Defer(() => { });
        monitor.Start();
        Assert.AreEqual(0, starts);
        Assert.IsFalse(monitor.TryBeginTick());
        lease.Dispose();
        Assert.AreEqual(1, starts);
    }

    [TestMethod]
    public void SealRejectsLateTicksStartsAndDeferrals()
    {
        int starts = 0, stops = 0, plays = 0;
        var monitor = new PlaybackMonitorLifetime(() => starts++, () => stops++);
        monitor.Start();
        var lease = monitor.Defer(() => plays++);
        monitor.Seal();
        monitor.Start();
        monitor.Defer(() => plays++).Dispose();
        lease.Dispose();
        monitor.Stop();
        Assert.IsTrue(monitor.IsSealed);
        Assert.IsFalse(monitor.TryBeginTick());
        Assert.AreEqual(1, starts);
        Assert.AreEqual(1, stops);
        Assert.AreEqual(1, plays);
    }

    [TestMethod]
    public void ReentrantTickIsRejectedAndFailedDeferralReleasesLease()
    {
        int starts = 0, stops = 0;
        var monitor = new PlaybackMonitorLifetime(() => starts++, () => stops++);
        monitor.Start();
        Assert.IsTrue(monitor.TryBeginTick());
        Assert.IsFalse(monitor.TryBeginTick());
        monitor.EndTick();
        var failure = new InvalidOperationException("Synthetic play subscriber fault.");
        Assert.AreSame(failure, Assert.ThrowsExactly<InvalidOperationException>(() =>
            monitor.Defer(() => throw failure)));
        Assert.AreEqual(2, starts);
        Assert.AreEqual(1, stops);
        Assert.IsTrue(monitor.TryBeginTick());
        monitor.EndTick();
    }
}
