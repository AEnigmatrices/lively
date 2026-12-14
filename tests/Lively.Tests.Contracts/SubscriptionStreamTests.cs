using Grpc.Core;
using Lively.Grpc.Client;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class SubscriptionStreamTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    private sealed class Reader : IAsyncStreamReader<int>
    {
        private readonly Func<Reader, CancellationToken, Task<bool>> next;
        internal Reader(Func<Reader, CancellationToken, Task<bool>> next) => this.next = next;
        public int Current { get; set; }
        public Task<bool> MoveNext(CancellationToken cancellationToken) => next(this, cancellationToken);
    }

    private static AsyncServerStreamingCall<int> Call(Reader reader, Action dispose) =>
        new AsyncServerStreamingCall<int>(reader, Task.FromResult(new Metadata()),
            () => Status.DefaultSuccess, () => new Metadata(), dispose);

    [TestMethod]
    public async Task OpenResyncPrecedesOrderedMessagesAndDisposal()
    {
        using var stop = new CancellationTokenSource();
        var steps = new List<string>();
        int count = 0;
        await SubscriptionStream.ReadAsync(token =>
        {
            Assert.AreEqual(stop.Token, token);
            steps.Add("open");
            return Call(new Reader((reader, moveToken) =>
            {
                Assert.AreEqual(token, moveToken);
                reader.Current = ++count;
                return Task.FromResult(count <= 2);
            }), () => steps.Add("dispose"));
        }, _ =>
        {
            steps.Add("resync");
            return Task.CompletedTask;
        }, (value, _) =>
        {
            steps.Add(value.ToString());
            return Task.CompletedTask;
        }, stop.Token).WaitAsync(Guard);
        CollectionAssert.AreEqual(new[] { "open", "resync", "1", "2", "dispose" }, steps);
    }

    [TestMethod]
    public async Task CancellationDuringReadSuppressesLateMessage()
    {
        using var stop = new CancellationTokenSource();
        var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        int messages = 0, disposals = 0;
        var task = SubscriptionStream.ReadAsync(_ => Call(new Reader((_, _) => pending.Task),
            () => disposals++), _ => Task.CompletedTask, (_, _) =>
        {
            messages++;
            return Task.CompletedTask;
        }, stop.Token);
        stop.Cancel();
        pending.TrySetResult(true);
        try { await task.WaitAsync(Guard); Assert.Fail("Expected cancellation."); }
        catch (OperationCanceledException error) { Assert.AreEqual(stop.Token, error.CancellationToken); }
        Assert.AreEqual(0, messages);
        Assert.AreEqual(1, disposals);
    }

    [TestMethod]
    public async Task FailedReadDisposesAttemptAndPropagatesFault()
    {
        var expected = new InvalidOperationException("Synthetic read failure.");
        int disposals = 0;
        var actual = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            SubscriptionStream.ReadAsync(_ => Call(new Reader((_, _) => Task.FromException<bool>(expected)),
                () => disposals++), _ => Task.CompletedTask, (_, _) => Task.CompletedTask,
                CancellationToken.None).WaitAsync(Guard));
        Assert.AreSame(expected, actual);
        Assert.AreEqual(1, disposals);
    }

    [TestMethod]
    public async Task PreCancelledAttemptDoesNotOpenCall()
    {
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        try
        {
            await SubscriptionStream.ReadAsync<int>(_ => throw new InvalidOperationException("Unexpected open."),
                _ => Task.CompletedTask, (_, _) => Task.CompletedTask, stop.Token);
            Assert.Fail("Expected cancellation.");
        }
        catch (OperationCanceledException error) { Assert.AreEqual(stop.Token, error.CancellationToken); }
    }

    [TestMethod]
    public async Task SharedLifetimeStopsBothWorkersBeforeCleanup()
    {
        var entered1 = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered2 = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release1 = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release2 = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int cleanups = 0;
        var lifetime = new SubscriptionLifetime(token =>
        {
            entered1.TrySetResult(token);
            entered2.TrySetResult(token);
            return Task.WhenAll(release1.Task, release2.Task);
        }, () => Interlocked.Increment(ref cleanups), _ => Assert.Fail("Unexpected fault."));
        try
        {
            var token1 = await entered1.Task.WaitAsync(Guard);
            var token2 = await entered2.Task.WaitAsync(Guard);
            var completion = lifetime.Stop();
            Assert.IsTrue(token1.IsCancellationRequested);
            Assert.IsTrue(token2.IsCancellationRequested);
            release1.TrySetResult();
            Assert.IsFalse(completion.IsCompleted);
            Assert.AreEqual(0, cleanups);
            release2.TrySetResult();
            await completion.WaitAsync(Guard);
            Assert.AreEqual(1, cleanups);
        }
        finally
        {
            release1.TrySetResult();
            release2.TrySetResult();
            await lifetime.Stop().WaitAsync(Guard);
        }
    }
}
