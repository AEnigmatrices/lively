using Lively.Grpc.Client;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class SubscriptionLifetimeTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    [TestMethod]
    public async Task PreCancelledExternalTokenPreventsInvocation()
    {
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        int calls = 0;
        try
        {
            await BoundedCommandWait.RunAsync<int>(_ =>
            {
                calls++;
                return Task.FromResult(1);
            }, Guard, stop.Token);
            Assert.Fail("Expected cancellation.");
        }
        catch (OperationCanceledException error) { Assert.AreEqual(stop.Token, error.CancellationToken); }
        Assert.AreEqual(0, calls);
    }

    [TestMethod]
    public async Task ExternalCancellationReleasesWaitAndCancelsInnerToken()
    {
        using var stop = new CancellationTokenSource();
        var pending = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken inner = default;
        var wait = BoundedCommandWait.RunAsync<int>(token =>
        {
            inner = token;
            return pending.Task;
        }, Guard, stop.Token);
        try
        {
            stop.Cancel();
            try { await wait.WaitAsync(Guard); Assert.Fail("Expected cancellation."); }
            catch (OperationCanceledException error) { Assert.AreEqual(stop.Token, error.CancellationToken); }
            Assert.IsTrue(inner.IsCancellationRequested);
            Assert.IsFalse(pending.Task.IsCompleted);
            pending.TrySetResult(2);
            Assert.IsTrue(wait.IsCanceled);
        }
        finally { pending.TrySetResult(2); }
    }

    [TestMethod]
    public async Task ExternalTokenAllowsNormalResponse()
    {
        using var stop = new CancellationTokenSource();
        CancellationToken inner = default;
        var value = await BoundedCommandWait.RunAsync<int>(token =>
        {
            inner = token;
            return Task.FromResult(42);
        }, Guard, stop.Token);
        Assert.AreEqual(42, value);
        Assert.IsTrue(inner.CanBeCanceled);
        Assert.IsFalse(inner.IsCancellationRequested);
    }

    [TestMethod]
    public async Task StopDoesNotJoinWorkerAndDefersCleanup()
    {
        var entered = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int cleanups = 0;
        var lifetime = new SubscriptionLifetime(token =>
        {
            entered.TrySetResult(token);
            return release.Task;
        }, () => Interlocked.Increment(ref cleanups), _ => Assert.Fail("Unexpected fault."));
        try
        {
            var token = await entered.Task.WaitAsync(Guard);
            var stop = lifetime.Stop();
            Assert.AreSame(stop, lifetime.Stop());
            Assert.IsTrue(token.IsCancellationRequested);
            Assert.IsFalse(stop.IsCompleted);
            Assert.AreEqual(0, cleanups);
            release.TrySetResult();
            await stop.WaitAsync(Guard);
            Assert.AreEqual(1, cleanups);
        }
        finally { release.TrySetResult(); await lifetime.Stop().WaitAsync(Guard); }
    }

    [TestMethod]
    public async Task WorkerCanRequestOwnStopWithoutSelfJoin()
    {
        var ready = new TaskCompletionSource<SubscriptionLifetime>(TaskCreationOptions.RunContinuationsAsynchronously);
        var requested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int cleanups = 0;
        var lifetime = new SubscriptionLifetime(async token =>
        {
            var own = await ready.Task;
            _ = own.Stop();
            Assert.IsTrue(token.IsCancellationRequested);
            requested.TrySetResult();
        }, () => Interlocked.Increment(ref cleanups), _ => Assert.Fail("Unexpected fault."));
        ready.TrySetResult(lifetime);
        await requested.Task.WaitAsync(Guard);
        await lifetime.Stop().WaitAsync(Guard);
        Assert.AreEqual(1, cleanups);
    }

    [TestMethod]
    public async Task WorkerFaultIsReportedAndCleanupStillRuns()
    {
        var failure = new InvalidOperationException("Synthetic subscription failure.");
        var reported = new List<Exception>();
        int cleanups = 0;
        var lifetime = new SubscriptionLifetime(_ => Task.FromException(failure),
            () => Interlocked.Increment(ref cleanups), reported.Add);
        await lifetime.Stop().WaitAsync(Guard);
        Assert.AreEqual(1, reported.Count);
        Assert.AreSame(failure, reported[0]);
        Assert.AreEqual(1, cleanups);
    }
}
