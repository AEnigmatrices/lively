using Lively.RPC;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class ServerChangeStreamTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    private sealed class Source
    {
        private EventHandler? changed;
        internal int Adds { get; private set; }
        internal int Removes { get; private set; }
        internal bool Attached => changed != null;
        internal void Add(EventHandler handler) { changed += handler; Adds++; }
        internal void Remove(EventHandler handler) { changed -= handler; Removes++; }
        internal void Raise() => changed?.Invoke(this, EventArgs.Empty);
    }

    private static async Task ExpectCancellation(Task task, CancellationToken token)
    {
        try { await task.WaitAsync(Guard); Assert.Fail("Expected cancellation."); }
        catch (OperationCanceledException error) { Assert.AreEqual(token, error.CancellationToken); }
    }

    [TestMethod]
    public async Task InitialNotificationFollowsHandlerRegistration()
    {
        using var stop = new CancellationTokenSource();
        var source = new Source();
        int writes = 0;
        var run = ServerChangeStream.RunAsync(source.Add, source.Remove, () =>
        {
            Assert.IsTrue(source.Attached);
            writes++;
            stop.Cancel();
            return Task.CompletedTask;
        }, stop.Token);
        await ExpectCancellation(run, stop.Token);
        Assert.AreEqual(1, writes);
        Assert.AreEqual(1, source.Adds);
        Assert.AreEqual(1, source.Removes);
        Assert.IsFalse(source.Attached);
    }

    [TestMethod]
    public async Task ChangesDuringWriteCoalesceIntoOnePendingNotification()
    {
        using var stop = new CancellationTokenSource();
        var source = new Source();
        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int writes = 0, active = 0, peak = 0;
        var run = ServerChangeStream.RunAsync(source.Add, source.Remove, async () =>
        {
            active++;
            peak = Math.Max(peak, active);
            try
            {
                if (++writes == 1)
                {
                    first.TrySetResult();
                    await release.Task;
                }
                else
                {
                    second.TrySetResult();
                    stop.Cancel();
                }
            }
            finally { active--; }
        }, stop.Token);
        try
        {
            await first.Task.WaitAsync(Guard);
            Assert.IsTrue(source.Attached);
            for (int i = 0; i < 100; i++)
                source.Raise();
            Assert.AreEqual(1, writes);
            Assert.AreEqual(1, source.Adds);
            release.TrySetResult();
            await second.Task.WaitAsync(Guard);
            await ExpectCancellation(run, stop.Token);
            Assert.AreEqual(2, writes);
            Assert.AreEqual(1, peak);
            Assert.AreEqual(1, source.Removes);
        }
        finally
        {
            stop.Cancel();
            release.TrySetResult();
            await ExpectCancellation(run, stop.Token);
        }
    }

    [TestMethod]
    public async Task CancellationWhileIdleDetachesHandler()
    {
        using var stop = new CancellationTokenSource();
        var source = new Source();
        int writes = 0;
        var run = ServerChangeStream.RunAsync(source.Add, source.Remove, () =>
        {
            writes++;
            return Task.CompletedTask;
        }, stop.Token);
        Assert.IsTrue(source.Attached);
        Assert.AreEqual(1, writes);
        Assert.IsFalse(run.IsCompleted);
        stop.Cancel();
        await ExpectCancellation(run, stop.Token);
        Assert.IsFalse(source.Attached);
        Assert.AreEqual(1, source.Removes);
        source.Raise();
        Assert.AreEqual(1, writes);
    }

    [TestMethod]
    public async Task FailedWriteDetachesHandlerAndPropagatesFault()
    {
        var source = new Source();
        var failure = new InvalidOperationException("Synthetic write failure.");
        var actual = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            ServerChangeStream.RunAsync(source.Add, source.Remove,
                () => Task.FromException(failure), CancellationToken.None).WaitAsync(Guard));
        Assert.AreSame(failure, actual);
        Assert.AreEqual(1, source.Adds);
        Assert.AreEqual(1, source.Removes);
        Assert.IsFalse(source.Attached);
    }

    [TestMethod]
    public async Task PreCancelledCallDoesNotAttachOrWrite()
    {
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        var source = new Source();
        await ExpectCancellation(ServerChangeStream.RunAsync(source.Add, source.Remove,
            () => throw new InvalidOperationException("Unexpected write."), stop.Token), stop.Token);
        Assert.AreEqual(0, source.Adds);
        Assert.AreEqual(0, source.Removes);
    }
}
