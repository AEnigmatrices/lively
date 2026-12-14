using Grpc.Core;
using Lively.Grpc.Client;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class BoundedFiniteStreamTests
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
    public async Task EmptyFiniteStreamCompletesAndDisposes()
    {
        int disposals = 0;
        var result = await BoundedFiniteStream.ReadAsync(_ =>
            Call(new Reader((_, _) => Task.FromResult(false)), () => disposals++), Guard);
        Assert.AreEqual(0, result.Count);
        Assert.AreEqual(1, disposals);
    }

    [TestMethod]
    public async Task CompleteFiniteStreamPreservesOrderAndDisposes()
    {
        int count = 0, disposals = 0;
        CancellationToken observed = default;
        var result = await BoundedFiniteStream.ReadAsync(token =>
        {
            observed = token;
            return Call(new Reader((reader, moveToken) =>
            {
                Assert.AreEqual(token, moveToken);
                reader.Current = ++count;
                return Task.FromResult(count <= 3);
            }), () => disposals++);
        }, Guard);
        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, result);
        Assert.IsTrue(observed.CanBeCanceled);
        Assert.AreEqual(1, disposals);
    }

    [TestMethod]
    public async Task FailedFiniteStreamDoesNotReturnPartialResult()
    {
        int count = 0, disposals = 0;
        var failure = new InvalidOperationException("Synthetic stream failure.");
        var actual = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            BoundedFiniteStream.ReadAsync(_ => Call(new Reader((reader, _) =>
            {
                reader.Current = ++count;
                return count == 1 ? Task.FromResult(true) : Task.FromException<bool>(failure);
            }), () => disposals++), Guard));
        Assert.AreSame(failure, actual);
        Assert.AreEqual(1, disposals);
    }

    [TestMethod]
    public async Task PendingFiniteStreamTimesOutAndDisposesOnLateCompletion()
    {
        var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var disposed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int count = 0, disposals = 0;
        CancellationToken observed = default;
        try
        {
            var result = BoundedFiniteStream.ReadAsync(token =>
            {
                observed = token;
                return Call(new Reader((reader, moveToken) =>
                {
                    Assert.AreEqual(token, moveToken);
                    reader.Current = ++count;
                    return count == 1 ? Task.FromResult(true) : pending.Task;
                }), () =>
                {
                    Interlocked.Increment(ref disposals);
                    disposed.TrySetResult();
                });
            }, TimeSpan.Zero);
            await Assert.ThrowsExactlyAsync<TimeoutException>(() => result.WaitAsync(Guard));
            Assert.IsTrue(observed.IsCancellationRequested);
            Assert.AreEqual(2, count);
            Assert.IsFalse(pending.Task.IsCompleted);
            pending.TrySetResult(false);
            await disposed.Task.WaitAsync(Guard);
            Assert.AreEqual(1, disposals);
            Assert.IsTrue(result.IsFaulted);
        }
        finally { pending.TrySetResult(false); }
    }

    [TestMethod]
    public async Task SnapshotMembershipIsStableAndFailedRefreshPreservesState()
    {
        var state = new RpcMembershipSnapshot<int>();
        var source = new List<int> { 1, 2 };
        await state.RefreshAsync(() => Task.FromResult(source), CancellationToken.None);
        var old = state.Current;
        source.Clear();
        await state.RefreshAsync(() => Task.FromResult(new List<int> { 3 }), CancellationToken.None);
        var current = state.Current;
        await Assert.ThrowsExactlyAsync<TimeoutException>(() => state.RefreshAsync(
            () => Task.FromException<List<int>>(new TimeoutException()), CancellationToken.None));
        CollectionAssert.AreEqual(new[] { 1, 2 }, old);
        CollectionAssert.AreEqual(new[] { 3 }, current);
        Assert.AreSame(current, state.Current);
    }

    [TestMethod]
    public async Task SnapshotCancellationBeforePublicationPreservesState()
    {
        var state = new RpcMembershipSnapshot<int>();
        await state.RefreshAsync(() => Task.FromResult(new List<int> { 1 }), CancellationToken.None);
        var old = state.Current;
        using var cancellation = new CancellationTokenSource();
        var pending = new TaskCompletionSource<List<int>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var refresh = state.RefreshAsync(() => pending.Task, cancellation.Token);
        cancellation.Cancel();
        pending.TrySetResult(new List<int> { 2 });
        try
        {
            await refresh.WaitAsync(Guard);
            Assert.Fail("Expected cancellation.");
        }
        catch (OperationCanceledException error)
        {
            Assert.AreEqual(cancellation.Token, error.CancellationToken);
        }
        Assert.AreSame(old, state.Current);
    }

    [TestMethod]
    public async Task ExternalCancellationPreservesSnapshotAndDisposesLateStream()
    {
        var state = new RpcMembershipSnapshot<int>();
        await state.RefreshAsync(() => Task.FromResult(new List<int> { 1 }), CancellationToken.None);
        var old = state.Current;
        using var stop = new CancellationTokenSource();
        var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var disposed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken inner = default;
        var refresh = state.RefreshAsync(() => BoundedFiniteStream.ReadAsync(token =>
        {
            inner = token;
            return Call(new Reader((_, _) => pending.Task), () => disposed.TrySetResult());
        }, Guard, stop.Token), stop.Token);
        try
        {
            stop.Cancel();
            try { await refresh.WaitAsync(Guard); Assert.Fail("Expected cancellation."); }
            catch (OperationCanceledException error) { Assert.AreEqual(stop.Token, error.CancellationToken); }
            Assert.IsTrue(inner.IsCancellationRequested);
            Assert.AreSame(old, state.Current);
            Assert.IsFalse(pending.Task.IsCompleted);
            pending.TrySetResult(false);
            await disposed.Task.WaitAsync(Guard);
            Assert.AreSame(old, state.Current);
        }
        finally { pending.TrySetResult(false); }
    }
}
