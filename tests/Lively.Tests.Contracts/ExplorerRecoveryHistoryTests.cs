using Lively.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class ExplorerRecoveryHistoryTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    private sealed class RecoveryClock : TimeProvider
    {
        internal long Ticks;
        internal DateTimeOffset Utc = DateTimeOffset.UnixEpoch;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Ticks;
        public override DateTimeOffset GetUtcNow() => Utc;
    }

    [TestMethod]
    public void FirstRecoveryAndDuplicateIdentityDoNotTriggerRepeatedCrashPolicy()
    {
        var clock = new RecoveryClock();
        var history = new ExplorerRecoveryHistory(123, clock);
        Assert.IsFalse(history.IsNewExplorer(0));
        Assert.IsFalse(history.IsNewExplorer(123));
        Assert.IsTrue(history.IsNewExplorer(456));
        Assert.IsFalse(history.IsRepeatedCrash(30));
        // Checking a candidate does not record a successful recovery.
        Assert.AreEqual(123, history.PreviousPid);
        Assert.IsTrue(history.IsNewExplorer(456));
        history.RecordRecovery(456);
        Assert.AreEqual(456, history.PreviousPid);
        Assert.IsFalse(history.IsNewExplorer(456));
        Assert.IsTrue(history.IsRepeatedCrash(30));
    }

    [TestMethod]
    public void RepeatedCrashUsesElapsedTimeAndInclusiveConfiguredBoundary()
    {
        var clock = new RecoveryClock();
        var history = new ExplorerRecoveryHistory(1, clock);
        history.RecordRecovery(2);
        clock.Ticks = TimeSpan.FromSeconds(30).Ticks;
        clock.Utc = clock.Utc.AddDays(100);
        Assert.IsTrue(history.IsRepeatedCrash(30));
        Assert.IsFalse(history.IsRepeatedCrash(29));
        clock.Ticks += TimeSpan.TicksPerMillisecond;
        clock.Utc = clock.Utc.AddDays(-200);
        Assert.IsFalse(history.IsRepeatedCrash(30));
        Assert.IsTrue(history.IsRepeatedCrash(31));
        history.RecordRecovery(3);
        Assert.IsTrue(history.IsRepeatedCrash(0));
    }

    [TestMethod]
    public async Task WarningCoalescesPendingDispatchAndJoinsShutdown()
    {
        var events = new DesktopEventLifetime((error, _) => Assert.Fail(error.ToString()));
        var warning = new ExplorerRecoveryWarning(events);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        Assert.IsTrue(warning.TryQueue(_ => { calls++; return release.Task; }));
        Assert.IsFalse(warning.TryQueue(_ => { calls++; return Task.CompletedTask; }));
        var drain = events.SealAsync();
        try { Assert.IsFalse(drain.IsCompleted); }
        finally
        {
            release.TrySetResult();
            await drain.WaitAsync(Guard);
        }
        Assert.AreEqual(1, calls);
        Assert.IsFalse(warning.TryQueue(_ => { calls++; return Task.CompletedTask; }));
    }

    [TestMethod]
    public async Task WarningFailureReleasesReservationForLaterNotification()
    {
        var failure = new InvalidOperationException("Synthetic notification failure.");
        var errors = new List<Exception>();
        var events = new DesktopEventLifetime((error, _) => errors.Add(error));
        var warning = new ExplorerRecoveryWarning(events);
        Assert.IsTrue(warning.TryQueue(_ => throw failure));
        Assert.AreSame(failure, errors.Single());
        int calls = 0;
        Assert.IsTrue(warning.TryQueue(_ => { calls++; return Task.CompletedTask; }));
        await events.SealAsync().WaitAsync(Guard);
        Assert.AreEqual(1, calls);
    }
}
