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
}
