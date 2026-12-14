using Grpc.Core;
using Lively.Grpc.Client;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class InteractiveCallLifetimeTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    private static AsyncUnaryCall<int> Call(Task<int> response, Action dispose) =>
        new AsyncUnaryCall<int>(response, Task.FromResult(new Metadata()),
            () => Status.DefaultSuccess, () => new Metadata(), dispose);

    private static InteractiveCallLifetime Lifetime() =>
        new InteractiveCallLifetime(_ => Assert.Fail("Unexpected lifetime failure."));

    private static async Task ExpectCancellation(Task task)
    {
        try { await task.WaitAsync(Guard); Assert.Fail("Expected cancellation."); }
        catch (OperationCanceledException) { }
    }

    [TestMethod]
    public async Task InteractiveSuccessReturnsExactResponseAndDisposes()
    {
        var lifetime = Lifetime();
        int disposals = 0;
        try
        {
            var response = await lifetime.RunAsync(token =>
            {
                Assert.IsTrue(token.CanBeCanceled);
                Assert.IsFalse(token.IsCancellationRequested);
                return Call(Task.FromResult(42), () => disposals++);
            });
            Assert.AreEqual(42, response);
            Assert.AreEqual(1, disposals);
        }
        finally { await lifetime.Stop().WaitAsync(Guard); }
    }

    [TestMethod]
    public async Task InteractiveFailurePropagatesAndDisposes()
    {
        var lifetime = Lifetime();
        var failure = new InvalidOperationException("Synthetic RPC failure.");
        int disposals = 0;
        try
        {
            var actual = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
                lifetime.RunAsync(_ => Call(Task.FromException<int>(failure), () => disposals++)));
            Assert.AreSame(failure, actual);
            Assert.AreEqual(1, disposals);
        }
        finally { await lifetime.Stop().WaitAsync(Guard); }
    }

    [TestMethod]
    public async Task InteractiveCallRemainsPendingUntilResponse()
    {
        var lifetime = Lifetime();
        var pending = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        int disposals = 0;
        var wait = lifetime.RunAsync(_ => Call(pending.Task, () => disposals++));
        try
        {
            Assert.IsFalse(wait.IsCompleted);
            Assert.AreEqual(0, disposals);
            pending.TrySetResult(7);
            Assert.AreEqual(7, await wait.WaitAsync(Guard));
            Assert.AreEqual(1, disposals);
        }
        finally
        {
            pending.TrySetResult(7);
            await lifetime.Stop().WaitAsync(Guard);
        }
    }

    [TestMethod]
    public async Task StopReleasesCallerButRetainsPendingCallUntilCompletion()
    {
        var lifetime = Lifetime();
        var pending = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken observed = default;
        int disposals = 0;
        var wait = lifetime.RunAsync(token =>
        {
            observed = token;
            return Call(pending.Task, () => Interlocked.Increment(ref disposals));
        });
        try
        {
            var stop = lifetime.Stop();
            Assert.IsTrue(lifetime.IsStopping);
            Assert.IsTrue(observed.IsCancellationRequested);
            await ExpectCancellation(wait);
            Assert.IsFalse(stop.IsCompleted);
            Assert.AreEqual(0, disposals);
            pending.TrySetResult(8);
            await stop.WaitAsync(Guard);
            Assert.AreEqual(1, disposals);
            Assert.IsTrue(wait.IsCanceled);
        }
        finally
        {
            pending.TrySetResult(8);
            await lifetime.Stop().WaitAsync(Guard);
        }
    }

    [TestMethod]
    public async Task LateResponseFaultStillDisposesCallAndCompletesStop()
    {
        var lifetime = Lifetime();
        var pending = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        int disposals = 0;
        var wait = lifetime.RunAsync(_ => Call(pending.Task, () => Interlocked.Increment(ref disposals)));
        try
        {
            var stop = lifetime.Stop();
            await ExpectCancellation(wait);
            pending.TrySetException(new InvalidOperationException("Synthetic late fault."));
            await stop.WaitAsync(Guard);
            Assert.AreEqual(1, disposals);
            Assert.IsTrue(wait.IsCanceled);
        }
        finally
        {
            pending.TrySetResult(0);
            await lifetime.Stop().WaitAsync(Guard);
        }
    }

    [TestMethod]
    public async Task StopRejectsNewCallsAndSharesCompletion()
    {
        var lifetime = Lifetime();
        var stopped = lifetime.Stop();
        Assert.AreSame(stopped, lifetime.Stop());
        await stopped.WaitAsync(Guard);
        int starts = 0;
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => lifetime.RunAsync(_ =>
        {
            starts++;
            return Call(Task.FromResult(1), () => { });
        }));
        Assert.AreEqual(0, starts);
        Assert.IsTrue(lifetime.IsStopping);
    }
}
