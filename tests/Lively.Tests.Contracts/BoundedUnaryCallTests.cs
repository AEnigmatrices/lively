using Grpc.Core;
using Lively.Grpc.Client;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class BoundedUnaryCallTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    private static AsyncUnaryCall<T> CreateCall<T>(Task<T> response, Action dispose) =>
        new AsyncUnaryCall<T>(response, Task.FromResult(new Metadata()),
            () => Status.DefaultSuccess, () => new Metadata(), dispose);

    [TestMethod]
    public async Task SuccessfulUnaryCallReturnsExactResponseAndDisposes()
    {
        var response = new object();
        int disposals = 0;
        CancellationToken observed = default;
        var actual = await BoundedUnaryCall.RunAsync(token =>
        {
            observed = token;
            return CreateCall(Task.FromResult(response), () => disposals++);
        }, Guard);
        Assert.AreSame(response, actual);
        Assert.AreEqual(1, disposals);
        Assert.IsTrue(observed.CanBeCanceled);
        Assert.IsFalse(observed.IsCancellationRequested);
    }

    [TestMethod]
    public async Task FailedUnaryCallPropagatesFaultAndDisposes()
    {
        int disposals = 0;
        var failure = new InvalidOperationException("Synthetic RPC fault.");
        var actual = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            BoundedUnaryCall.RunAsync(_ => CreateCall(Task.FromException<string>(failure),
                () => disposals++), Guard));
        Assert.AreSame(failure, actual);
        Assert.AreEqual(1, disposals);
    }

    [TestMethod]
    public async Task TimedOutUnaryCallCancelsAndDisposesAfterLateCompletion()
    {
        var response = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var disposed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken observed = default;
        int calls = 0, disposals = 0;
        try
        {
            var bounded = BoundedUnaryCall.RunAsync(token =>
            {
                observed = token;
                calls++;
                return CreateCall(response.Task, () =>
                {
                    Interlocked.Increment(ref disposals);
                    disposed.TrySetResult();
                });
            }, TimeSpan.Zero);
            await Assert.ThrowsExactlyAsync<TimeoutException>(() => bounded.WaitAsync(Guard));
            Assert.IsTrue(observed.IsCancellationRequested);
            Assert.AreEqual(1, calls);
            Assert.IsFalse(response.Task.IsCompleted);
            response.TrySetResult("late");
            await disposed.Task.WaitAsync(Guard);
            Assert.AreEqual(1, disposals);
            Assert.IsTrue(bounded.IsFaulted);
        }
        finally
        {
            response.TrySetResult("late");
        }
    }
}
