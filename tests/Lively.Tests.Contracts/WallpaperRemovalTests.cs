using Lively.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class WallpaperRemovalTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    [TestMethod]
    public async Task ProcessRemovalReturnsBeforeBlockingOperationCompletes()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        // Dedicated caller lets the test detect accidental synchronous blocking
        // without hanging the test runner or requiring any native renderer.
        var invocation = Task.Factory.StartNew(() => WallpaperRemoval.RunAsync(true, () =>
        {
            entered.TrySetResult();
            release.Task.GetAwaiter().GetResult();
        }), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        try
        {
            await entered.Task.WaitAsync(Guard);
            var removal = await invocation.WaitAsync(Guard);
            Assert.IsFalse(removal.IsCompleted);
        }
        finally
        {
            release.TrySetResult();
            await invocation.Unwrap().WaitAsync(Guard);
        }
    }

    [TestMethod]
    public async Task NonProcessRemovalPreservesCallerThread()
    {
        var caller = Environment.CurrentManagedThreadId;
        int observed = 0;
        var removal = WallpaperRemoval.RunAsync(false, () => observed = Environment.CurrentManagedThreadId);
        Assert.IsTrue(removal.IsCompletedSuccessfully);
        Assert.AreEqual(caller, observed);
        await removal.WaitAsync(Guard);
    }

    [TestMethod]
    public async Task ProcessRemovalPropagatesFailure()
    {
        var expected = new InvalidOperationException("Synthetic removal failure.");
        var observed = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            WallpaperRemoval.RunAsync(true, () => throw expected).WaitAsync(Guard));
        Assert.AreSame(expected, observed);
    }

    [TestMethod]
    public async Task ActiveRemovalRetiresAllAndAwaitsBeforeRemoving()
    {
        var active = new List<int> { 1, 2, 3 };
        var retired = new List<int>();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var removal = WallpaperRemoval.RemoveActiveAsync(active, new[] { 1, 2 },
            item => retired.Add(item), async item =>
            {
                if (item == 1)
                {
                    entered.TrySetResult();
                    await release.Task;
                }
            });
        try
        {
            await entered.Task.WaitAsync(Guard);
            CollectionAssert.AreEqual(new[] { 1, 2 }, retired);
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, active);
            Assert.IsFalse(removal.IsCompleted);
        }
        finally
        {
            release.TrySetResult();
            await removal.WaitAsync(Guard);
        }
        CollectionAssert.AreEqual(new[] { 3 }, active);
    }

    [TestMethod]
    public async Task FailedActiveRemovalRetainsOnlyFailureAndContinues()
    {
        var active = new List<int> { 1, 2, 3 };
        var failure = new InvalidOperationException("Synthetic close failure.");
        var visited = new List<int>();
        var observed = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            WallpaperRemoval.RemoveActiveAsync(active, active.ToArray(), _ => { }, async item =>
            {
                await Task.Yield();
                visited.Add(item);
                if (item == 2) throw failure;
            }).WaitAsync(Guard));
        Assert.AreSame(failure, observed);
        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, visited);
        CollectionAssert.AreEqual(new[] { 2 }, active);
    }

    [TestMethod]
    public async Task MultipleRemovalFailuresAreAggregated()
    {
        var active = new List<int> { 1, 2 };
        var first = new InvalidOperationException("First.");
        var second = new InvalidOperationException("Second.");
        var error = await Assert.ThrowsExactlyAsync<AggregateException>(() =>
            WallpaperRemoval.RemoveActiveAsync(active, active.ToArray(), _ => { },
                item => Task.FromException(item == 1 ? first : second)).WaitAsync(Guard));
        CollectionAssert.AreEqual(new Exception[] { first, second }, error.InnerExceptions.ToArray());
        CollectionAssert.AreEqual(new[] { 1, 2 }, active);
    }

    [TestMethod]
    public async Task ActiveCloseRetainsMutationGateUntilComplete()
    {
        using var gate = new SemaphoreSlim(1, 1);
        var active = new List<int> { 1 };
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var close = DesktopMutationSequence.RunAsync(gate, () =>
            WallpaperRemoval.RemoveActiveAsync(active, active.ToArray(), _ => { }, async _ =>
            {
                entered.TrySetResult();
                await release.Task;
            }));
        var next = DesktopMutationSequence.RunAsync(gate, () =>
        {
            Assert.AreEqual(0, active.Count);
            return Task.CompletedTask;
        });
        try
        {
            await entered.Task.WaitAsync(Guard);
            Assert.IsFalse(next.IsCompleted);
        }
        finally
        {
            release.TrySetResult();
            await Task.WhenAll(close, next).WaitAsync(Guard);
        }
    }

    [TestMethod]
    public async Task PendingCleanupRetryAwaitsAndRetainsOnlyFailures()
    {
        var pending = new List<int> { 1, 2, 3 };
        var visited = new List<int>();
        var failure = new InvalidOperationException("Synthetic retry failure.");
        var error = await Assert.ThrowsExactlyAsync<AggregateException>(() =>
            WallpaperAttachmentTransaction.RetryCleanupAsync(pending, async item =>
            {
                await Task.Yield();
                visited.Add(item);
                if (item == 2) throw failure;
            }).WaitAsync(Guard));
        Assert.AreSame(failure, error.InnerExceptions.Single());
        CollectionAssert.AreEqual(new[] { 3, 2, 1 }, visited);
        CollectionAssert.AreEqual(new[] { 2 }, pending);
    }
}
