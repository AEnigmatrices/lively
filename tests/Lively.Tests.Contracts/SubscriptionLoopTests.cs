using Lively.Grpc.Client;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class SubscriptionLoopTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    [TestMethod]
    public async Task EndOfStreamRetriesOnlyAfterDelay()
    {
        using var stop = new CancellationTokenSource();
        var delayed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int attempts = 0, delays = 0, active = 0, peak = 0;
        var loop = SubscriptionLoop.RunAsync(token =>
        {
            active++;
            peak = Math.Max(peak, active);
            if (++attempts == 2)
                stop.Cancel();
            active--;
            return Task.CompletedTask;
        }, token =>
        {
            delays++;
            delayed.TrySetResult();
            return release.Task.WaitAsync(token);
        }, _ => Assert.Fail("EOF is not an exception."), stop.Token);
        try
        {
            await delayed.Task.WaitAsync(Guard);
            Assert.AreEqual(1, attempts);
            Assert.AreEqual(1, delays);
            Assert.IsFalse(loop.IsCompleted);
            release.TrySetResult();
            await loop.WaitAsync(Guard);
            Assert.AreEqual(2, attempts);
            Assert.AreEqual(1, peak);
            Assert.AreEqual(1, delays);
        }
        finally { stop.Cancel(); release.TrySetResult(); await loop.WaitAsync(Guard); }
    }

    [TestMethod]
    public async Task FailureIsReportedAndRetriedAfterDelay()
    {
        using var stop = new CancellationTokenSource();
        var expected = new InvalidOperationException("Synthetic subscription failure.");
        var reports = new List<Exception>();
        int attempts = 0, delays = 0;
        await SubscriptionLoop.RunAsync(token =>
        {
            if (++attempts == 1)
                return Task.FromException(expected);
            stop.Cancel();
            return Task.CompletedTask;
        }, token =>
        {
            delays++;
            return Task.CompletedTask;
        }, reports.Add, stop.Token).WaitAsync(Guard);
        Assert.AreEqual(2, attempts);
        Assert.AreEqual(1, delays);
        Assert.AreEqual(1, reports.Count);
        Assert.AreSame(expected, reports[0]);
    }

    [TestMethod]
    public async Task CancelledTokenPreventsInitialAttempt()
    {
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        await SubscriptionLoop.RunAsync(_ => throw new InvalidOperationException("Unexpected attempt."),
            _ => throw new InvalidOperationException("Unexpected delay."),
            _ => Assert.Fail("Unexpected report."), stop.Token).WaitAsync(Guard);
    }

    [TestMethod]
    public async Task CancellationDuringDelayPreventsReconnect()
    {
        using var stop = new CancellationTokenSource();
        var delayed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int attempts = 0;
        var loop = SubscriptionLoop.RunAsync(_ =>
        {
            attempts++;
            return Task.CompletedTask;
        }, token =>
        {
            delayed.TrySetResult();
            return Task.Delay(Timeout.InfiniteTimeSpan, token);
        }, _ => Assert.Fail("Unexpected report."), stop.Token);
        try
        {
            await delayed.Task.WaitAsync(Guard);
            stop.Cancel();
            await loop.WaitAsync(Guard);
            Assert.AreEqual(1, attempts);
        }
        finally { stop.Cancel(); await loop.WaitAsync(Guard); }
    }

    [TestMethod]
    public async Task CancellationDuringAttemptDoesNotReportOrRetry()
    {
        using var stop = new CancellationTokenSource();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int attempts = 0;
        var loop = SubscriptionLoop.RunAsync(token =>
        {
            attempts++;
            entered.TrySetResult();
            return Task.Delay(Timeout.InfiniteTimeSpan, token);
        }, _ => throw new InvalidOperationException("Unexpected delay."),
            _ => Assert.Fail("Unexpected report."), stop.Token);
        try
        {
            await entered.Task.WaitAsync(Guard);
            stop.Cancel();
            await loop.WaitAsync(Guard);
            Assert.AreEqual(1, attempts);
        }
        finally { stop.Cancel(); await loop.WaitAsync(Guard); }
    }
}
