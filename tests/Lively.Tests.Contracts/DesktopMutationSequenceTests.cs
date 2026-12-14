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
}
