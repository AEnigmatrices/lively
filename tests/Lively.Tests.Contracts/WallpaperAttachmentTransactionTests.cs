using Lively.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class WallpaperAttachmentTransactionTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    private sealed class Candidate(int id)
    {
        internal int Id { get; } = id;
        internal bool Attached { get; set; }
        internal bool Disposed { get; set; }
    }

    private static Task Run(int[] targets, List<Candidate> active, List<Candidate> pending,
        Func<Candidate, Task> prepare, Action<IReadOnlyList<Candidate>>? configure = null,
        Action<Candidate>? dispose = null, Func<int, Candidate>? create = null) =>
        WallpaperAttachmentTransaction.RunAsync(targets, create ?? (id => new Candidate(id)),
            prepare, configure ?? (_ => { }), item => item.Attached,
            active, pending, item =>
            {
                (dispose ?? (candidate => candidate.Disposed = true))(item);
                return Task.CompletedTask;
            });

    [TestMethod]
    public async Task EntireArrangementPublishesOnlyAfterAllCandidatesAttach()
    {
        var active = new List<Candidate>();
        var pending = new List<Candidate>();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var running = Run(new[] { 1, 2 }, active, pending, async item =>
        {
            if (item.Id == 2)
            {
                entered.TrySetResult();
                await release.Task;
            }
            item.Attached = true;
        }, group =>
        {
            Assert.AreEqual(0, active.Count);
            Assert.AreEqual(2, group.Count);
        });
        try
        {
            await entered.Task.WaitAsync(Guard);
            Assert.AreEqual(0, active.Count);
        }
        finally
        {
            release.TrySetResult();
            await running.WaitAsync(Guard);
        }
        CollectionAssert.AreEqual(new[] { 1, 2 }, active.Select(x => x.Id).ToArray());
        Assert.AreEqual(0, pending.Count);
    }

    [TestMethod]
    public async Task SingleAttachmentFailureDoesNotPublishOrRemoveExistingWallpaper()
    {
        var previous = new Candidate(9) { Attached = true };
        var active = new List<Candidate> { previous };
        var pending = new List<Candidate>();
        var disposed = new List<int>();
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            Run(new[] { 1 }, active, pending, _ => Task.CompletedTask,
                dispose: item => disposed.Add(item.Id)).WaitAsync(Guard));
        Assert.AreSame(previous, active.Single());
        CollectionAssert.AreEqual(new[] { 1 }, disposed);
    }

    [TestMethod]
    public async Task LaterAttachmentFailureRollsBackEveryCreatedCandidateInReverseOrder()
    {
        var active = new List<Candidate>();
        var pending = new List<Candidate>();
        var disposed = new List<int>();
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            Run(new[] { 1, 2, 3 }, active, pending, item =>
            {
                item.Attached = item.Id == 1;
                return Task.CompletedTask;
            }, dispose: item => disposed.Add(item.Id)).WaitAsync(Guard));
        Assert.AreEqual(0, active.Count);
        CollectionAssert.AreEqual(new[] { 2, 1 }, disposed);
    }

    [TestMethod]
    public async Task FactoryFailureRollsBackEarlierCandidates()
    {
        var active = new List<Candidate>();
        var disposed = new List<int>();
        var failure = new InvalidOperationException("Synthetic factory failure.");
        var observed = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            Run(new[] { 1, 2 }, active, new(), item =>
            {
                item.Attached = true;
                return Task.CompletedTask;
            }, dispose: item => disposed.Add(item.Id),
                create: id => id == 2 ? throw failure : new Candidate(id)).WaitAsync(Guard));
        Assert.AreSame(failure, observed);
        Assert.AreEqual(0, active.Count);
        CollectionAssert.AreEqual(new[] { 1 }, disposed);
    }

    [TestMethod]
    public async Task LostAttachmentDuringConfigurationRollsBackWholeGroup()
    {
        var active = new List<Candidate>();
        var disposed = new List<int>();
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            Run(new[] { 1, 2 }, active, new(), item =>
            {
                item.Attached = true;
                return Task.CompletedTask;
            }, group => group[0].Attached = false,
            item => disposed.Add(item.Id)).WaitAsync(Guard));
        Assert.AreEqual(0, active.Count);
        CollectionAssert.AreEqual(new[] { 2, 1 }, disposed);
    }

    [TestMethod]
    public async Task RollbackFailureRetainsOwnershipAndStillCleansOtherCandidates()
    {
        var active = new List<Candidate>();
        var pending = new List<Candidate>();
        var disposed = new List<int>();
        var cleanup = new InvalidOperationException("Synthetic cleanup failure.");
        var error = await Assert.ThrowsExactlyAsync<AggregateException>(() =>
            Run(new[] { 1, 2 }, active, pending, item =>
            {
                item.Attached = item.Id == 1;
                return Task.CompletedTask;
            }, dispose: item =>
            {
                if (item.Id == 2) throw cleanup;
                disposed.Add(item.Id);
            }).WaitAsync(Guard));
        Assert.AreEqual(0, active.Count);
        CollectionAssert.AreEqual(new[] { 1 }, disposed);
        Assert.AreSame(cleanup, error.InnerExceptions[1]);
        Assert.AreEqual(2, pending.Single().Id);
        Assert.ThrowsExactly<AggregateException>(() =>
            WallpaperAttachmentTransaction.RetryCleanup(pending, _ => throw cleanup));
        Assert.AreEqual(1, pending.Count);
        WallpaperAttachmentTransaction.RetryCleanup(pending, item => disposed.Add(item.Id));
        Assert.AreEqual(0, pending.Count);
        CollectionAssert.AreEqual(new[] { 1, 2 }, disposed);
    }

    [TestMethod]
    public async Task EmptyArrangementDoesNotCreateOrPublish()
    {
        var active = new List<Candidate>();
        await Run(Array.Empty<int>(), active, new(), _ => throw new InvalidOperationException(),
            create: _ => throw new InvalidOperationException()).WaitAsync(Guard);
        Assert.AreEqual(0, active.Count);
    }

    [TestMethod]
    public async Task PreparationExceptionRollsBackEvenTheFailingCandidate()
    {
        var previous = new Candidate(9) { Attached = true };
        var active = new List<Candidate> { previous };
        var pending = new List<Candidate>();
        var disposed = new List<int>();
        var failure = new InvalidOperationException("Synthetic startup failure.");
        var observed = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            Run(new[] { 1, 2, 3 }, active, pending, async item =>
            {
                await Task.Yield();
                if (item.Id == 2)
                    throw failure;
                item.Attached = true;
            }, dispose: item => disposed.Add(item.Id)).WaitAsync(Guard));
        Assert.AreSame(failure, observed);
        Assert.AreSame(previous, active.Single());
        CollectionAssert.AreEqual(new[] { 2, 1 }, disposed);
        Assert.AreEqual(0, pending.Count);
    }

    [TestMethod]
    public async Task ConfigurationExceptionRollsBackAllAttachedCandidates()
    {
        var active = new List<Candidate>();
        var pending = new List<Candidate>();
        var disposed = new List<int>();
        var failure = new InvalidOperationException("Synthetic group configuration failure.");
        var observed = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            Run(new[] { 1, 2, 3 }, active, pending, item =>
            {
                item.Attached = true;
                return Task.CompletedTask;
            }, group =>
            {
                Assert.AreEqual(3, group.Count);
                Assert.AreEqual(0, active.Count);
                throw failure;
            }, item => disposed.Add(item.Id)).WaitAsync(Guard));
        Assert.AreSame(failure, observed);
        Assert.AreEqual(0, active.Count);
        CollectionAssert.AreEqual(new[] { 3, 2, 1 }, disposed);
        Assert.AreEqual(0, pending.Count);
    }

    [TestMethod]
    public void CleanupRetryRetainsOnlyFailuresAndContinuesThroughAllEntries()
    {
        var pending = new List<Candidate> { new(1), new(2), new(3) };
        var visited = new List<int>();
        var failure = new InvalidOperationException("Synthetic retry failure.");
        var observed = Assert.ThrowsExactly<AggregateException>(() =>
            WallpaperAttachmentTransaction.RetryCleanup(pending, item =>
            {
                visited.Add(item.Id);
                if (item.Id == 2)
                    throw failure;
                item.Disposed = true;
            }));
        CollectionAssert.AreEqual(new[] { 3, 2, 1 }, visited);
        Assert.AreSame(failure, observed.InnerExceptions.Single());
        Assert.AreEqual(2, pending.Single().Id);
        WallpaperAttachmentTransaction.RetryCleanup(pending, item => item.Disposed = true);
        Assert.AreEqual(0, pending.Count);
    }

    [TestMethod]
    public async Task RollbackAwaitsEachDisposalAndRetainsMutationGate()
    {
        using var gate = new SemaphoreSlim(1, 1);
        var active = new List<Candidate>();
        var pending = new List<Candidate>();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var order = new List<int>();
        var failure = new InvalidOperationException("Synthetic attachment failure.");
        var mutation = DesktopMutationSequence.RunAsync(gate, async () =>
        {
            await WallpaperAttachmentTransaction.RunAsync(new[] { 1, 2 }, id => new Candidate(id),
                item =>
                {
                    if (item.Id == 2)
                        throw failure;
                    item.Attached = true;
                    return Task.CompletedTask;
                }, _ => { }, item => item.Attached, active, pending, async item =>
                {
                    order.Add(item.Id);
                    if (item.Id == 2)
                    {
                        started.TrySetResult();
                        await release.Task;
                    }
                    item.Disposed = true;
                });
        });
        var competing = DesktopMutationSequence.RunAsync(gate, () =>
        {
            order.Add(3);
            return Task.CompletedTask;
        });
        try
        {
            await started.Task.WaitAsync(Guard);
            Assert.IsFalse(mutation.IsCompleted);
            Assert.IsFalse(competing.IsCompleted);
            Assert.AreEqual(0, active.Count);
            CollectionAssert.AreEqual(new[] { 2 }, order);
        }
        finally
        {
            release.TrySetResult();
            var observed = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => mutation.WaitAsync(Guard));
            Assert.AreSame(failure, observed);
            await competing.WaitAsync(Guard);
        }
        CollectionAssert.AreEqual(new[] { 2, 1, 3 }, order);
        Assert.AreEqual(0, pending.Count);
    }

    [TestMethod]
    public async Task AsynchronousRollbackFailureRetainsOnlyFailedCandidate()
    {
        var active = new List<Candidate>();
        var pending = new List<Candidate>();
        var disposed = new List<int>();
        var original = new InvalidOperationException("Synthetic attachment failure.");
        var cleanup = new InvalidOperationException("Synthetic asynchronous disposal failure.");
        var observed = await Assert.ThrowsExactlyAsync<AggregateException>(() =>
            WallpaperAttachmentTransaction.RunAsync(new[] { 1, 2 }, id => new Candidate(id),
                item =>
                {
                    if (item.Id == 2) throw original;
                    item.Attached = true;
                    return Task.CompletedTask;
                }, _ => { }, item => item.Attached, active, pending, async item =>
                {
                    await Task.Yield();
                    if (item.Id == 2) throw cleanup;
                    disposed.Add(item.Id);
                }).WaitAsync(Guard));
        Assert.AreSame(original, observed.InnerExceptions[0]);
        Assert.AreSame(cleanup, observed.InnerExceptions[1]);
        Assert.AreEqual(2, pending.Single().Id);
        CollectionAssert.AreEqual(new[] { 1 }, disposed);
        Assert.AreEqual(0, active.Count);
    }
}
