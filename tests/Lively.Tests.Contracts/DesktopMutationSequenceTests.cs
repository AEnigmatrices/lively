using Lively.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class DesktopMutationSequenceTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    [TestMethod]
    public async Task ResetWaitsForEachRestoreBeforeReleasingGate()
    {
        using var gate = new SemaphoreSlim(1, 1);
        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var order = new List<int>();
        var reset = DesktopMutationSequence.RunAsync(gate, () =>
            DesktopMutationSequence.RestoreAsync(new[] { 1, 2 }, false, async item =>
            {
                order.Add(item);
                if (item == 1)
                {
                    entered.TrySetResult();
                    await first.Task;
                }
            }));
        try
        {
            await entered.Task.WaitAsync(Guard);
            Assert.IsFalse(reset.IsCompleted);
            Assert.AreEqual(0, gate.CurrentCount);
            CollectionAssert.AreEqual(new[] { 1 }, order);
        }
        finally
        {
            first.TrySetResult();
            await reset.WaitAsync(Guard);
        }
        CollectionAssert.AreEqual(new[] { 1, 2 }, order);
        Assert.AreEqual(1, gate.CurrentCount);
    }

    [TestMethod]
    public async Task CompetingMutationWaitsForEntireReset()
    {
        using var gate = new SemaphoreSlim(1, 1);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var order = new List<int>();
        var reset = DesktopMutationSequence.RunAsync(gate, async () =>
        {
            order.Add(1);
            await release.Task;
            order.Add(2);
        });
        var next = DesktopMutationSequence.RunAsync(gate, () =>
        {
            order.Add(3);
            return Task.CompletedTask;
        });
        try
        {
            Assert.IsFalse(next.IsCompleted);
            CollectionAssert.AreEqual(new[] { 1 }, order);
        }
        finally
        {
            release.TrySetResult();
            await Task.WhenAll(reset, next).WaitAsync(Guard);
        }
        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, order);
    }

    [TestMethod]
    public async Task DuplicateRestoresOnlyFirstSnapshotItem()
    {
        var restored = new List<int>();
        await DesktopMutationSequence.RestoreAsync(new[] { 1, 2, 3 }, true, item =>
        {
            restored.Add(item);
            return Task.CompletedTask;
        }).WaitAsync(Guard);
        CollectionAssert.AreEqual(new[] { 1 }, restored);
    }

    [TestMethod]
    public async Task EmptySnapshotDoesNotLaunch()
    {
        await DesktopMutationSequence.RestoreAsync(Array.Empty<int>(), false, _ =>
            throw new InvalidOperationException("Unexpected launch.")).WaitAsync(Guard);
    }

    [TestMethod]
    public async Task FailedMutationReleasesGateAndPreservesError()
    {
        using var gate = new SemaphoreSlim(1, 1);
        var expected = new InvalidOperationException("Synthetic failure.");
        var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            DesktopMutationSequence.RunAsync(gate, () => Task.FromException(expected)).WaitAsync(Guard));
        Assert.AreSame(expected, error);
        var ran = false;
        await DesktopMutationSequence.RunAsync(gate, () =>
        {
            ran = true;
            return Task.CompletedTask;
        }).WaitAsync(Guard);
        Assert.IsTrue(ran);
        Assert.AreEqual(1, gate.CurrentCount);
    }

    [TestMethod]
    public async Task FailedOrUnavailableRestoreRemainsPendingAndLaterItemsProceed()
    {
        var pending = new List<int> { 1, 2, 3 };
        var visited = new List<int>();
        await DesktopMutationSequence.RestorePendingAsync(pending, item =>
        {
            visited.Add(item);
            return Task.FromResult(item == 2);
        }).WaitAsync(Guard);
        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, visited);
        CollectionAssert.AreEqual(new[] { 1, 3 }, pending);
        await DesktopMutationSequence.RestorePendingAsync(pending, _ => Task.FromResult(true)).WaitAsync(Guard);
        Assert.AreEqual(0, pending.Count);
    }

    [TestMethod]
    public void NewRestoreIntentSupersedesEarlierEntryForSameDisplay()
    {
        var pending = new List<(int Display, string Wallpaper)> { (1, "old"), (2, "other") };
        // Fix the generic tuple type explicitly so the display field name is preserved.
        DesktopMutationSequence.RememberPending<(int Display, string Wallpaper)>(pending, (1, "new"),
            (existing, incoming) => existing.Display == incoming.Display);
        CollectionAssert.AreEqual(new[] { (2, "other"), (1, "new") }, pending);
    }

    [TestMethod]
    public async Task SnapshotHandlesSuccessfulLoadRemovingItsOwnRestoreIntent()
    {
        var pending = new List<int> { 1, 2, 3 };
        var visited = new List<int>();
        await DesktopMutationSequence.RestorePendingAsync(pending, item =>
        {
            visited.Add(item);
            pending.Remove(item);
            if (item == 1)
                pending.Remove(2);
            return Task.FromResult(true);
        }).WaitAsync(Guard);
        CollectionAssert.AreEqual(new[] { 1, 3 }, visited);
        Assert.AreEqual(0, pending.Count);
    }

    [TestMethod]
    public async Task RestoreExceptionPreservesUnfinishedIntent()
    {
        var pending = new List<int> { 1, 2, 3 };
        var failure = new InvalidOperationException("Synthetic restore failure.");
        var observed = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            DesktopMutationSequence.RestorePendingAsync(pending, item =>
                item == 2 ? Task.FromException<bool>(failure) : Task.FromResult(true)).WaitAsync(Guard));
        Assert.AreSame(failure, observed);
        CollectionAssert.AreEqual(new[] { 2, 3 }, pending);
    }

    [TestMethod]
    public async Task DisplayMutationAwaitsRemovalAndRestoreBeforeCompetingLoad()
    {
        using var gate = new SemaphoreSlim(1, 1);
        var pending = new List<int>();
        var active = new List<int> { 1 };
        var removing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finishRemoval = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var restoring = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finishRestore = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var displayChange = DesktopMutationSequence.RunAsync(gate, async () =>
        {
            await WallpaperRemoval.RemoveActiveAsync(active, active.ToArray(), _ => { }, async _ =>
            {
                removing.TrySetResult();
                await finishRemoval.Task;
            });
            DesktopMutationSequence.RememberPending(pending, 1, (a, b) => a == b);
            await DesktopMutationSequence.RestorePendingAsync(pending, async item =>
            {
                restoring.TrySetResult();
                await finishRestore.Task;
                active.Add(item);
                return true;
            });
        });
        var competing = DesktopMutationSequence.RunAsync(gate, () =>
        {
            Assert.AreEqual(0, pending.Count);
            CollectionAssert.AreEqual(new[] { 1 }, active);
            return Task.CompletedTask;
        });
        try
        {
            await removing.Task.WaitAsync(Guard);
            Assert.IsFalse(competing.IsCompleted);
            finishRemoval.TrySetResult();
            await restoring.Task.WaitAsync(Guard);
            Assert.IsFalse(competing.IsCompleted);
            CollectionAssert.AreEqual(new[] { 1 }, pending);
            Assert.AreEqual(0, active.Count);
        }
        finally
        {
            finishRemoval.TrySetResult();
            finishRestore.TrySetResult();
            await Task.WhenAll(displayChange, competing).WaitAsync(Guard);
        }
    }

    [TestMethod]
    public async Task QueuedRecoveryRechecksEventAfterCompetingMutation()
    {
        using var gate = new SemaphoreSlim(1, 1);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int currentWorker = 1;
        int calls = 0;
        var replacing = DesktopMutationSequence.RunAsync(gate, async () =>
        {
            await release.Task;
            currentWorker = 2;
        });
        var staleRecovery = DesktopMutationSequence.RunIfAsync(gate,
            () => currentWorker == 1, () =>
            {
                calls++;
                return Task.CompletedTask;
            });
        try
        {
            Assert.IsFalse(staleRecovery.IsCompleted);
        }
        finally
        {
            release.TrySetResult();
            await Task.WhenAll(replacing, staleRecovery).WaitAsync(Guard);
        }
        Assert.AreEqual(0, calls);
        Assert.AreEqual(1, gate.CurrentCount);
    }

    [TestMethod]
    public async Task RepeatedRecoveryNotificationObservesUpdatedIdentity()
    {
        using var gate = new SemaphoreSlim(1, 1);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int recovered = 0;
        int calls = 0;
        Task Recover() => DesktopMutationSequence.RunIfAsync(gate, () => recovered != 2, async () =>
        {
            calls++;
            await release.Task;
            recovered = 2;
        });
        var first = Recover();
        var second = Recover();
        try
        {
            Assert.AreEqual(1, calls);
            Assert.IsFalse(second.IsCompleted);
        }
        finally
        {
            release.TrySetResult();
            await Task.WhenAll(first, second).WaitAsync(Guard);
        }
        Assert.AreEqual(1, calls);
        Assert.AreEqual(2, recovered);
    }

    [TestMethod]
    public async Task RecoveryFailureReleasesGateAndAllowsRetry()
    {
        using var gate = new SemaphoreSlim(1, 1);
        var expected = new InvalidOperationException("Synthetic recovery failure.");
        var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            DesktopMutationSequence.RunIfAsync(gate, () => true,
                () => Task.FromException(expected)).WaitAsync(Guard));
        Assert.AreSame(expected, error);
        bool recovered = false;
        await DesktopMutationSequence.RunIfAsync(gate, () => true, () =>
        {
            recovered = true;
            return Task.CompletedTask;
        }).WaitAsync(Guard);
        Assert.IsTrue(recovered);
        Assert.AreEqual(1, gate.CurrentCount);
    }

    [TestMethod]
    public async Task RecoveryPredicateFailureReleasesGate()
    {
        using var gate = new SemaphoreSlim(1, 1);
        var expected = new InvalidOperationException("Synthetic relevance failure.");
        var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            DesktopMutationSequence.RunIfAsync(gate, () => throw expected,
                () => throw new InvalidOperationException("Unexpected recovery.")).WaitAsync(Guard));
        Assert.AreSame(expected, error);
        Assert.AreEqual(1, gate.CurrentCount);
    }

    [TestMethod]
    public async Task ShutdownAdmissionHasOneConcurrentWinner()
    {
        var lifetime = new DesktopMutationLifetime();
        Assert.IsFalse(lifetime.IsStopping);
        var results = await Task.WhenAll(Enumerable.Range(0, 32)
            .Select(_ => Task.Run(lifetime.TryBeginShutdown))).WaitAsync(Guard);
        Assert.AreEqual(1, results.Count(x => x));
        Assert.IsTrue(lifetime.IsStopping);
        Assert.IsFalse(lifetime.TryBeginShutdown());
    }

    [TestMethod]
    public async Task ExitRefreshForRemovedInstanceIsSkippedAfterMutation()
    {
        using var gate = new SemaphoreSlim(1, 1);
        var lifetime = new DesktopMutationLifetime();
        var exited = new object();
        var active = new List<object> { exited };
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var removal = DesktopMutationSequence.RunAsync(gate, async () =>
        {
            await release.Task;
            active.Remove(exited);
            active.Add(new object());
        });
        var refresh = lifetime.RefreshExitedAsync(gate, active, exited,
            () => throw new InvalidOperationException("Stale exit refresh."));
        try
        {
            Assert.IsFalse(refresh.IsCompleted);
        }
        finally
        {
            release.TrySetResult();
            await Task.WhenAll(removal, refresh).WaitAsync(Guard);
        }
        Assert.AreEqual(1, active.Count);
        Assert.AreEqual(1, gate.CurrentCount);
    }

    [TestMethod]
    public async Task NaturalExitRefreshRunsForRetainedInstanceUnderGate()
    {
        using var gate = new SemaphoreSlim(1, 1);
        var lifetime = new DesktopMutationLifetime();
        var exited = new object();
        var active = new List<object> { exited };
        var calls = 0;
        await lifetime.RefreshExitedAsync(gate, active, exited, () =>
        {
            Assert.AreEqual(0, gate.CurrentCount);
            calls++;
        }).WaitAsync(Guard);
        Assert.AreEqual(1, calls);
        Assert.AreSame(exited, active.Single());
        Assert.AreEqual(1, gate.CurrentCount);
    }

    [TestMethod]
    public async Task QueuedExitRefreshSkipsAfterShutdownBegins()
    {
        using var gate = new SemaphoreSlim(1, 1);
        var lifetime = new DesktopMutationLifetime();
        var exited = new object();
        var active = new List<object> { exited };
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var mutation = DesktopMutationSequence.RunAsync(gate, () => release.Task);
        var refresh = lifetime.RefreshExitedAsync(gate, active, exited,
            () => throw new InvalidOperationException("Refresh after shutdown."));
        try
        {
            Assert.IsFalse(refresh.IsCompleted);
            Assert.IsTrue(lifetime.TryBeginShutdown());
        }
        finally
        {
            release.TrySetResult();
            await Task.WhenAll(mutation, refresh).WaitAsync(Guard);
        }
        Assert.AreEqual(1, gate.CurrentCount);
    }

    [TestMethod]
    public async Task ExitRefreshFailureReleasesMutationGate()
    {
        using var gate = new SemaphoreSlim(1, 1);
        var lifetime = new DesktopMutationLifetime();
        var exited = new object();
        var active = new List<object> { exited };
        var failure = new InvalidOperationException("Synthetic refresh failure.");
        var observed = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            lifetime.RefreshExitedAsync(gate, active, exited, () => throw failure).WaitAsync(Guard));
        Assert.AreSame(failure, observed);
        Assert.AreEqual(1, gate.CurrentCount);
    }
}
