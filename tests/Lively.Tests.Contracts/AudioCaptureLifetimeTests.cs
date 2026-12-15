using Lively.Common.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class AudioCaptureLifetimeTests
{
    private sealed class Capture(string? device)
    {
        internal string? Device = device;
        internal int Starts, Stops, Releases;
    }

    private sealed class Harness
    {
        internal readonly List<Capture> Captures = new();
        internal readonly AudioCaptureLifetime<Capture> Lifetime;
        internal bool FailStart;

        internal Harness() => Lifetime = new(id =>
        {
            var capture = new Capture(id);
            Captures.Add(capture);
            return capture;
        }, capture =>
        {
            capture.Starts++;
            if (FailStart)
                throw new IOException("Synthetic capture start failure.");
        }, capture => capture.Stops++, capture => capture.Releases++);
    }

    [TestMethod]
    public void NotificationsBeforeStartAndAfterExplicitStopDoNotAcquireCapture()
    {
        var h = new Harness();
        h.Lifetime.Restart();
        Assert.AreEqual(0, h.Captures.Count);
        h.Lifetime.Start("selected");
        var first = h.Captures.Single();
        h.Lifetime.Stop();
        h.Lifetime.Restart();
        Assert.AreEqual(1, h.Captures.Count);
        Assert.AreEqual(1, first.Stops);
        Assert.AreEqual(0, first.Releases);
        Assert.IsFalse(h.Lifetime.IsCurrent(first));
        h.Lifetime.RecordingStopped(first);
        Assert.AreEqual(1, first.Releases);
    }

    [TestMethod]
    public void DuplicateStartKeepsCurrentButRestartPreservesSelectedDevice()
    {
        var h = new Harness();
        h.Lifetime.Start("selected");
        h.Lifetime.Start("selected");
        Assert.AreEqual(1, h.Captures.Count);
        var first = h.Captures.Single();
        h.Lifetime.Restart();
        var next = h.Captures[1];
        Assert.AreEqual("selected", next.Device);
        Assert.AreEqual(1, first.Stops);
        Assert.IsFalse(h.Lifetime.IsCurrent(first));
        Assert.IsTrue(h.Lifetime.IsCurrent(next));
        h.Lifetime.RecordingStopped(first);
        h.Lifetime.RecordingStopped(first);
        Assert.AreEqual(1, first.Releases);
        Assert.IsTrue(h.Lifetime.IsCurrent(next));
    }

    [TestMethod]
    public void ExplicitStartAfterStopCreatesFreshGenerationBeforeLateCallback()
    {
        var h = new Harness();
        h.Lifetime.Start(null);
        var first = h.Captures.Single();
        h.Lifetime.Stop();
        h.Lifetime.Start("second");
        var next = h.Captures[1];
        h.Lifetime.RecordingStopped(first);
        Assert.AreEqual(1, first.Releases);
        Assert.IsTrue(h.Lifetime.IsCurrent(next));
        Assert.AreEqual(0, next.Releases);
    }

    [TestMethod]
    public void UnexpectedStopClearsCurrentAndExplicitStartCanRetry()
    {
        var h = new Harness();
        h.Lifetime.Start(null);
        var first = h.Captures.Single();
        h.Lifetime.RecordingStopped(first);
        Assert.IsFalse(h.Lifetime.IsCurrent(first));
        h.Lifetime.Start(null);
        Assert.AreEqual(2, h.Captures.Count);
        Assert.AreEqual(1, first.Releases);
        Assert.IsTrue(h.Lifetime.IsCurrent(h.Captures[1]));
    }

    [TestMethod]
    public void FailedStartReleasesGenerationOnceAndCanRetry()
    {
        var h = new Harness { FailStart = true };
        Assert.ThrowsExactly<IOException>(() => h.Lifetime.Start(null));
        var first = h.Captures.Single();
        Assert.IsFalse(h.Lifetime.IsCurrent(first));
        Assert.AreEqual(1, first.Releases);
        h.Lifetime.RecordingStopped(first);
        Assert.AreEqual(1, first.Releases);
        h.FailStart = false;
        h.Lifetime.Start(null);
        Assert.IsTrue(h.Lifetime.IsCurrent(h.Captures[1]));
    }

    [TestMethod]
    public void SealPreventsAllFutureAcquisitionButAllowsLateRelease()
    {
        var h = new Harness();
        h.Lifetime.Start(null);
        var first = h.Captures.Single();
        h.Lifetime.Seal();
        h.Lifetime.Seal();
        h.Lifetime.Restart();
        h.Lifetime.Start("ignored");
        Assert.AreEqual(1, h.Captures.Count);
        Assert.AreEqual(1, first.Stops);
        Assert.IsFalse(h.Lifetime.IsCurrent(first));
        h.Lifetime.RecordingStopped(first);
        Assert.AreEqual(1, first.Releases);
    }
}
