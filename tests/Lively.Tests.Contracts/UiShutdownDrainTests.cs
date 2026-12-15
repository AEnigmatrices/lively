using Lively.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class UiShutdownDrainTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    [TestMethod]
    public async Task SealIsIndependentOfBlockedCleanupAndConcurrentCallsShareWorker()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        var drain = new UiShutdownDrain(() =>
        {
            Interlocked.Increment(ref calls);
            entered.TrySetResult();
            release.Task.GetAwaiter().GetResult();
            return Task.CompletedTask;
        });
        drain.Seal();
        Assert.IsTrue(drain.IsSealed);
        Assert.AreEqual(0, calls);
        var first = drain.RunAsync();
        try
        {
            await entered.Task.WaitAsync(Guard);
            var joined = await Task.Factory.StartNew(() =>
            {
                drain.Seal();
                return drain.RunAsync();
            }).WaitAsync(Guard);
            Assert.AreSame(first, joined);
            Assert.IsFalse(first.IsCompleted);
            Assert.AreEqual(1, Volatile.Read(ref calls));
        }
        finally { release.TrySetResult(); await first.WaitAsync(Guard); }
    }

    [TestMethod]
    public async Task FaultedDrainRemainsSharedAndObservable()
    {
        var failure = new InvalidOperationException("Synthetic cleanup fault.");
        var drain = new UiShutdownDrain(() => Task.FromException(failure));
        var first = drain.RunAsync();
        Assert.AreSame(failure, await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => first.WaitAsync(Guard)));
        Assert.AreSame(first, drain.RunAsync());
        Assert.IsTrue(drain.IsSealed);
    }

    [TestMethod]
    public void UnconfirmedChildDoesNotPreventAttemptingOtherChildren()
    {
        var attempted = new List<int>();
        var released = new List<int>();
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            UiShutdownDrain.DrainChildren(new[] { 1, 2 }, child => attempted.Add(child), child =>
            {
                if (child == 1) return false;
                released.Add(child);
                return true;
            }));
        CollectionAssert.AreEqual(new[] { 1, 2 }, attempted);
        CollectionAssert.AreEqual(new[] { 2 }, released);
    }

    [TestMethod]
    public void StopAndReleaseFaultsArePreservedAndLaterChildrenStillDrain()
    {
        var stopFailure = new InvalidOperationException("Synthetic stop fault.");
        var releaseFailure = new IOException("Synthetic release fault.");
        var released = new List<int>();
        var error = Assert.ThrowsExactly<AggregateException>(() =>
            UiShutdownDrain.DrainChildren(new[] { 1, 2 }, child =>
            {
                if (child == 1) throw stopFailure;
            }, child =>
            {
                if (child == 1) throw releaseFailure;
                released.Add(child);
                return true;
            }));
        Assert.AreSame(stopFailure, error.InnerExceptions[0]);
        Assert.AreSame(releaseFailure, error.InnerExceptions[1]);
        CollectionAssert.AreEqual(new[] { 2 }, released);
    }

    [TestMethod]
    public async Task WriterDrainRunsAfterChildAttemptsEvenWhenExitIsUnconfirmed()
    {
        var failure = new InvalidOperationException("Synthetic unconfirmed child exit.");
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool attempted = false;
        var drain = UiShutdownDrain.DrainThenReleaseAsync(() =>
        {
            attempted = true;
            throw failure;
        }, () =>
        {
            Assert.IsTrue(attempted);
            return release.Task;
        });
        try { Assert.IsFalse(drain.IsCompleted); }
        finally { release.TrySetResult(); }
        Assert.AreSame(failure, await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => drain.WaitAsync(Guard)));
    }

    [TestMethod]
    public async Task ChildAndWriterFailuresAreBothPreserved()
    {
        var childFailure = new InvalidOperationException("Synthetic exit fault.");
        var writerFailure = new IOException("Synthetic disposal fault.");
        var drain = UiShutdownDrain.DrainThenReleaseAsync(() => throw childFailure,
            () => Task.FromException(writerFailure));
        var actual = await Assert.ThrowsExactlyAsync<AggregateException>(() => drain.WaitAsync(Guard));
        CollectionAssert.AreEqual(new Exception[] { childFailure, writerFailure }, actual.InnerExceptions.ToArray());
    }
}
