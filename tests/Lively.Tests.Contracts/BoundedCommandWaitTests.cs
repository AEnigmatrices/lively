using Lively.Grpc.Client;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class BoundedCommandWaitTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    [TestMethod]
    public async Task CompletedCommandReturnsWithoutCancellation()
    {
        CancellationToken observed = default;
        int calls = 0;
        await BoundedCommandWait.RunAsync(token =>
        {
            observed = token;
            calls++;
            return Task.CompletedTask;
        }, Guard);
        Assert.AreEqual(1, calls);
        Assert.IsTrue(observed.CanBeCanceled);
        Assert.IsFalse(observed.IsCancellationRequested);
    }

    [TestMethod]
    public async Task CommandFaultPropagatesWithoutRetry()
    {
        int calls = 0;
        var failure = new InvalidOperationException("Synthetic response failure.");
        var actual = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            BoundedCommandWait.RunAsync(_ =>
            {
                calls++;
                return Task.FromException(failure);
            }, Guard));
        Assert.AreSame(failure, actual);
        Assert.AreEqual(1, calls);
    }

    [TestMethod]
    public async Task PendingCommandTimeoutCancelsWithoutWaitingForLateFault()
    {
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken observed = default;
        int calls = 0;
        try
        {
            await Assert.ThrowsExactlyAsync<TimeoutException>(() =>
                BoundedCommandWait.RunAsync(token =>
                {
                    calls++;
                    observed = token;
                    return pending.Task;
                }, TimeSpan.Zero).WaitAsync(Guard));
            Assert.IsTrue(observed.IsCancellationRequested);
            Assert.IsFalse(pending.Task.IsCompleted);
            Assert.AreEqual(1, calls);
        }
        finally
        {
            pending.TrySetException(new InvalidOperationException("Synthetic late response."));
        }
    }

    [TestMethod]
    public async Task NegativeBudgetRejectsBeforeInvokingCommand()
    {
        int calls = 0;
        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() =>
            BoundedCommandWait.RunAsync(_ =>
            {
                calls++;
                return Task.CompletedTask;
            }, TimeSpan.FromSeconds(-1)));
        Assert.AreEqual(0, calls);
    }

    [TestMethod]
    public async Task SynchronousInvocationFailurePropagates()
    {
        var failure = new InvalidOperationException("Synthetic invocation failure.");
        var actual = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            BoundedCommandWait.RunAsync(_ => throw failure, Guard));
        Assert.AreSame(failure, actual);
    }

    [TestMethod]
    public async Task TypedResponseReturnsExactResult()
    {
        var expected = new object();
        var actual = await BoundedCommandWait.RunAsync<object>(
            _ => Task.FromResult(expected), Guard);
        Assert.AreSame(expected, actual);
    }

    [TestMethod]
    public async Task TypedResponseFaultPropagatesWithoutRetry()
    {
        var failure = new InvalidOperationException("Synthetic typed response failure.");
        int calls = 0;
        var actual = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            BoundedCommandWait.RunAsync<string>(_ =>
            {
                calls++;
                return Task.FromException<string>(failure);
            }, Guard));
        Assert.AreSame(failure, actual);
        Assert.AreEqual(1, calls);
    }

    [TestMethod]
    public async Task TypedResponseTimeoutDoesNotReturnLateResult()
    {
        var pending = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken observed = default;
        int calls = 0;
        try
        {
            var bounded = BoundedCommandWait.RunAsync<string>(token =>
            {
                observed = token;
                calls++;
                return pending.Task;
            }, TimeSpan.Zero);
            await Assert.ThrowsExactlyAsync<TimeoutException>(() => bounded.WaitAsync(Guard));
            Assert.IsTrue(observed.IsCancellationRequested);
            Assert.IsFalse(pending.Task.IsCompleted);
            pending.TrySetResult("late");
            Assert.IsTrue(bounded.IsFaulted);
            Assert.AreEqual(1, calls);
        }
        finally
        {
            pending.TrySetResult("late");
        }
    }
}
