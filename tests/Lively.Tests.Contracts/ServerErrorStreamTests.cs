using Lively.RPC;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class ServerErrorStreamTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    private sealed class Source
    {
        private EventHandler<Exception>? errors;
        internal int Adds { get; private set; }
        internal int Removes { get; private set; }
        internal bool Attached => errors != null;
        internal void Add(EventHandler<Exception> handler) { errors += handler; Adds++; }
        internal void Remove(EventHandler<Exception> handler) { errors -= handler; Removes++; }
        internal void Raise(Exception error) => errors?.Invoke(this, error);
    }

    private static TaskCompletionSource Signal() =>
        new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    private static async Task ExpectCancellation(Task task, CancellationToken token)
    {
        try { await task.WaitAsync(Guard); Assert.Fail("Expected cancellation."); }
        catch (OperationCanceledException error) { Assert.AreEqual(token, error.CancellationToken); }
    }

    [TestMethod]
    public async Task DistinctErrorsDuringWriteRetainAdmissionOrder()
    {
        using var stop = new CancellationTokenSource();
        var source = new Source();
        var entered = Signal();
        var release = Signal();
        var first = new Exception("first");
        var second = new Exception("second");
        var third = new Exception("third");
        var delivered = new List<Exception>();
        var run = ServerErrorStream.RunAsync(source.Add, source.Remove, async error =>
        {
            delivered.Add(error);
            if (delivered.Count == 1)
            {
                entered.TrySetResult();
                await release.Task;
            }
            else if (delivered.Count == 3)
                stop.Cancel();
        }, 2, stop.Token);
        try
        {
            Assert.IsTrue(source.Attached);
            Assert.AreEqual(0, delivered.Count);
            source.Raise(first);
            await entered.Task.WaitAsync(Guard);
            source.Raise(second);
            source.Raise(third);
            Assert.AreEqual(1, delivered.Count);
            release.TrySetResult();
            await ExpectCancellation(run, stop.Token);
            CollectionAssert.AreEqual(new[] { first, second, third }, delivered);
            Assert.AreEqual(1, source.Adds);
            Assert.AreEqual(1, source.Removes);
        }
        finally { stop.Cancel(); release.TrySetResult(); await ExpectCancellation(run, stop.Token); }
    }

    [TestMethod]
    public async Task OverflowDrainsAcceptedErrorsThenFailsExplicitly()
    {
        using var stop = new CancellationTokenSource();
        var source = new Source();
        var entered = Signal();
        var release = Signal();
        var first = new Exception("first");
        var second = new Exception("second");
        var third = new Exception("third");
        var delivered = new List<Exception>();
        var run = ServerErrorStream.RunAsync(source.Add, source.Remove, async error =>
        {
            delivered.Add(error);
            if (delivered.Count == 1)
            {
                entered.TrySetResult();
                await release.Task;
            }
        }, 2, stop.Token);
        try
        {
            source.Raise(first);
            await entered.Task.WaitAsync(Guard);
            source.Raise(second);
            source.Raise(third);
            for (int i = 0; i < 100; i++)
                source.Raise(new Exception("overflow"));
            Assert.AreEqual(1, delivered.Count);
            release.TrySetResult();
            await Assert.ThrowsExactlyAsync<ServerErrorStreamOverflowException>(() => run.WaitAsync(Guard));
            CollectionAssert.AreEqual(new[] { first, second, third }, delivered);
            Assert.IsFalse(source.Attached);
            Assert.AreEqual(1, source.Removes);
        }
        finally
        {
            stop.Cancel();
            release.TrySetResult();
            try { await run.WaitAsync(Guard); }
            catch (ServerErrorStreamOverflowException) { }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        }
    }

    [TestMethod]
    public async Task IdleCancellationDetachesWithoutSyntheticError()
    {
        using var stop = new CancellationTokenSource();
        var source = new Source();
        int writes = 0;
        var run = ServerErrorStream.RunAsync(source.Add, source.Remove, _ =>
        {
            writes++;
            return Task.CompletedTask;
        }, 2, stop.Token);
        Assert.IsTrue(source.Attached);
        stop.Cancel();
        await ExpectCancellation(run, stop.Token);
        source.Raise(new Exception("late"));
        Assert.AreEqual(0, writes);
        Assert.IsFalse(source.Attached);
        Assert.AreEqual(1, source.Removes);
    }

    [TestMethod]
    public async Task WriteFaultDetachesAndPropagatesOriginalFailure()
    {
        using var stop = new CancellationTokenSource();
        var source = new Source();
        var failure = new InvalidOperationException("Synthetic write failure.");
        var run = ServerErrorStream.RunAsync(source.Add, source.Remove, _ =>
            Task.FromException(failure), 2, stop.Token);
        source.Raise(new Exception("event"));
        var actual = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => run.WaitAsync(Guard));
        Assert.AreSame(failure, actual);
        Assert.AreEqual(1, source.Removes);
        Assert.IsFalse(source.Attached);
    }

    [TestMethod]
    public async Task PreCancelledCallDoesNotAttach()
    {
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        var source = new Source();
        await ExpectCancellation(ServerErrorStream.RunAsync(source.Add, source.Remove,
            _ => throw new InvalidOperationException("Unexpected write."), 2, stop.Token), stop.Token);
        Assert.AreEqual(0, source.Adds);
        Assert.AreEqual(0, source.Removes);
    }

    [TestMethod]
    public async Task CancellationDuringWriteSuppressesPendingErrorsAfterReturn()
    {
        using var stop = new CancellationTokenSource();
        var source = new Source();
        var entered = Signal();
        var release = Signal();
        int writes = 0;
        var run = ServerErrorStream.RunAsync(source.Add, source.Remove, async _ =>
        {
            writes++;
            entered.TrySetResult();
            await release.Task;
        }, 2, stop.Token);
        try
        {
            source.Raise(new Exception("first"));
            await entered.Task.WaitAsync(Guard);
            source.Raise(new Exception("pending"));
            stop.Cancel();
            Assert.IsFalse(run.IsCompleted);
            Assert.IsTrue(source.Attached);
            release.TrySetResult();
            await ExpectCancellation(run, stop.Token);
            Assert.AreEqual(1, writes);
            Assert.IsFalse(source.Attached);
        }
        finally { stop.Cancel(); release.TrySetResult(); await ExpectCancellation(run, stop.Token); }
    }
}
