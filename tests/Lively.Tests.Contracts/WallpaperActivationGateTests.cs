using Lively.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class WallpaperActivationGateTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    [TestMethod]
    public void EarlyLoadedIsDeferredUntilCommit()
    {
        var activation = new WallpaperActivationGate();
        Assert.IsFalse(activation.MarkLoaded());
        Assert.IsFalse(activation.IsActive);
        Assert.IsTrue(activation.Commit());
        Assert.IsTrue(activation.IsActive);
        Assert.IsFalse(activation.MarkLoaded());
        Assert.IsFalse(activation.Commit());
    }

    [TestMethod]
    public void LateLoadedActivatesCommittedWallpaperExactlyOnce()
    {
        var activation = new WallpaperActivationGate();
        Assert.IsFalse(activation.Commit());
        Assert.IsTrue(activation.IsActive);
        Assert.IsTrue(activation.MarkLoaded());
        Assert.IsFalse(activation.MarkLoaded());
    }

    [TestMethod]
    public void RollbackBeforeCommitRejectsAllLaterSignals()
    {
        var activation = new WallpaperActivationGate();
        Assert.IsFalse(activation.MarkLoaded());
        activation.Retire();
        Assert.IsFalse(activation.Commit());
        Assert.IsFalse(activation.MarkLoaded());
        Assert.IsFalse(activation.IsActive);
    }

    [TestMethod]
    public void RemovalAfterCommitBeforeReadinessPreventsActivation()
    {
        var activation = new WallpaperActivationGate();
        Assert.IsFalse(activation.Commit());
        activation.Retire();
        Assert.IsFalse(activation.MarkLoaded());
        Assert.IsFalse(activation.IsActive);
    }

    [TestMethod]
    public void RetirementInvalidatesPreviouslyClaimedActivation()
    {
        var activation = new WallpaperActivationGate();
        activation.MarkLoaded();
        Assert.IsTrue(activation.Commit());
        activation.Retire();
        activation.Retire();
        Assert.IsFalse(activation.IsActive);
        Assert.IsFalse(activation.Commit());
        Assert.IsFalse(activation.MarkLoaded());
    }

    [TestMethod]
    public async Task ConcurrentLoadedAndCommitHaveOneClaim()
    {
        var activation = new WallpaperActivationGate();
        var claims = await Task.WhenAll(Enumerable.Range(0, 16).Select(i =>
            Task.Run(() => i % 2 == 0 ? activation.MarkLoaded() : activation.Commit()))).WaitAsync(Guard);
        Assert.AreEqual(1, claims.Count(x => x));
    }

    [TestMethod]
    public async Task TransactionReturnsOnlyNewlyCommittedInstances()
    {
        var existing = new object();
        var active = new List<object> { existing };
        var pending = new List<object>();
        var first = new object();
        var second = new object();
        var result = await WallpaperAttachmentTransaction.RunAsync(new[] { first, second },
            item => item, _ => Task.CompletedTask, _ => { }, _ => true,
            active, pending, _ => Task.CompletedTask).WaitAsync(Guard);
        CollectionAssert.AreEqual(new[] { first, second }, result.ToArray());
        CollectionAssert.AreEqual(new[] { existing, first, second }, active.ToArray());
    }

    [TestMethod]
    public async Task FinalActivationWaitsForMutationAndSkipsRetiredInstance()
    {
        using var gate = new SemaphoreSlim(1, 1);
        var activation = new WallpaperActivationGate();
        activation.MarkLoaded();
        Assert.IsTrue(activation.Commit());
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var removal = DesktopMutationSequence.RunAsync(gate, async () =>
        {
            await release.Task;
            activation.Retire();
        });
        int applied = 0;
        var callback = activation.ApplyIfCurrentAsync(gate, () => true, () => applied++);
        try
        {
            Assert.IsFalse(callback.IsCompleted);
            Assert.AreEqual(0, applied);
        }
        finally
        {
            release.TrySetResult();
            await Task.WhenAll(removal, callback).WaitAsync(Guard);
        }
        Assert.AreEqual(0, applied);
        Assert.AreEqual(1, gate.CurrentCount);
    }

    [TestMethod]
    public async Task FinalActivationRechecksExternalRelevanceAfterWait()
    {
        using var gate = new SemaphoreSlim(1, 1);
        var activation = new WallpaperActivationGate();
        activation.Commit();
        Assert.IsTrue(activation.MarkLoaded());
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool relevant = true;
        var mutation = DesktopMutationSequence.RunAsync(gate, async () =>
        {
            await release.Task;
            relevant = false;
        });
        var callback = activation.ApplyIfCurrentAsync(gate, () => relevant,
            () => throw new InvalidOperationException("Obsolete activation."));
        try
        {
            Assert.IsFalse(callback.IsCompleted);
        }
        finally
        {
            release.TrySetResult();
            await Task.WhenAll(mutation, callback).WaitAsync(Guard);
        }
        Assert.AreEqual(1, gate.CurrentCount);
    }

    [TestMethod]
    public async Task UnclaimedActivationCannotApply()
    {
        using var gate = new SemaphoreSlim(1, 1);
        var activation = new WallpaperActivationGate();
        Assert.IsFalse(activation.Commit());
        await activation.ApplyIfCurrentAsync(gate, () => true,
            () => throw new InvalidOperationException("Wallpaper not loaded.")).WaitAsync(Guard);
        Assert.AreEqual(1, gate.CurrentCount);
    }

    [TestMethod]
    public async Task FinalActivationFailureReleasesMutationGate()
    {
        using var gate = new SemaphoreSlim(1, 1);
        var activation = new WallpaperActivationGate();
        activation.MarkLoaded();
        Assert.IsTrue(activation.Commit());
        var failure = new InvalidOperationException("Synthetic desktop update failure.");
        var observed = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            activation.ApplyIfCurrentAsync(gate, () => true, () =>
            {
                Assert.AreEqual(0, gate.CurrentCount);
                throw failure;
            }).WaitAsync(Guard));
        Assert.AreSame(failure, observed);
        bool next = false;
        await DesktopMutationSequence.RunAsync(gate, () =>
        {
            next = true;
            return Task.CompletedTask;
        }).WaitAsync(Guard);
        Assert.IsTrue(next);
        Assert.AreEqual(1, gate.CurrentCount);
    }
}
