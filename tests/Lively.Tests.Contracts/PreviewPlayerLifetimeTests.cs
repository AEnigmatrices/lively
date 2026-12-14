using Lively.Views;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class PreviewPlayerLifetimeTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    [TestMethod]
    public async Task DuplicateAndReentrantLoadsShareSingleAdmission()
    {
        var lifetime = new PreviewPlayerLifetime<object>();
        var player = new object();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task? reentrant = null;
        var first = lifetime.LoadAsync(async () =>
        {
            lifetime.Own(player);
            reentrant = lifetime.LoadAsync(() => throw new InvalidOperationException("Duplicate load."));
            await release.Task;
        });
        try
        {
            Assert.AreSame(first, reentrant);
            Assert.AreSame(first, lifetime.LoadAsync(() => throw new InvalidOperationException("Duplicate load.")));
            Assert.AreSame(player, lifetime.Player);
            Assert.IsFalse(lifetime.LoadSucceeded);
            Assert.IsFalse(lifetime.TryCleanup(_ => Assert.Fail(), _ => Assert.Fail(), _ => Assert.Fail(), out _));
            release.TrySetResult();
            await first.WaitAsync(Guard);
            Assert.IsTrue(lifetime.LoadSucceeded);
            Assert.AreSame(first, lifetime.LoadAsync(() => throw new InvalidOperationException("Duplicate load.")));
        }
        finally { release.TrySetResult(); }
    }

    [TestMethod]
    public async Task FailedLoadIsSharedAndRetainsPlayerForCleanup()
    {
        var lifetime = new PreviewPlayerLifetime<object>();
        var player = new object();
        var failure = new InvalidOperationException("Synthetic load fault.");
        var first = lifetime.LoadAsync(() =>
        {
            lifetime.Own(player);
            return Task.FromException(failure);
        });
        var second = lifetime.LoadAsync(() => throw new InvalidOperationException("Duplicate load."));
        Assert.AreSame(first, second);
        Assert.AreSame(failure, await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => first.WaitAsync(Guard)));
        Assert.IsFalse(lifetime.LoadSucceeded);
        Assert.AreSame(player, lifetime.Player);
        Assert.IsTrue(lifetime.TryCleanup(_ => { }, _ => { }, item => Assert.AreSame(player, item), out var errors));
        Assert.AreEqual(0, errors.Count);
        Assert.IsNull(lifetime.Player);
    }

    [TestMethod]
    public async Task CloseBeforeLoadPreventsLaterPlayerCreation()
    {
        var lifetime = new PreviewPlayerLifetime<object>();
        Assert.IsTrue(lifetime.TryCleanup(_ => Assert.Fail(), _ => Assert.Fail(), _ => Assert.Fail(), out var errors));
        Assert.AreEqual(0, errors.Count);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => lifetime.LoadAsync(() =>
        {
            Assert.Fail("Closed preview cannot initialize.");
            return Task.CompletedTask;
        }));
    }

    [TestMethod]
    public async Task DetachAndCloseFailuresDoNotBlockSuccessfulDisposal()
    {
        var lifetime = new PreviewPlayerLifetime<object>();
        await lifetime.LoadAsync(() => { lifetime.Own(new object()); return Task.CompletedTask; });
        var detach = new InvalidOperationException("Synthetic detach failure.");
        var close = new InvalidOperationException("Synthetic close failure.");
        var calls = 0;
        Assert.IsTrue(lifetime.TryCleanup(_ => throw detach, _ => throw close, _ => calls++, out var errors));
        Assert.AreEqual(2, errors.Count);
        Assert.AreSame(detach, errors[0]);
        Assert.AreSame(close, errors[1]);
        Assert.AreEqual(1, calls);
        Assert.IsNull(lifetime.Player);
        Assert.IsTrue(lifetime.TryCleanup(_ => Assert.Fail(), _ => Assert.Fail(), _ => Assert.Fail(), out _));
    }

    [TestMethod]
    public async Task DisposalFailureRetainsPlayerAndRetriesOnlyDisposal()
    {
        var lifetime = new PreviewPlayerLifetime<object>();
        var player = new object();
        await lifetime.LoadAsync(() => { lifetime.Own(player); return Task.CompletedTask; });
        var failure = new InvalidOperationException("Synthetic dispose fault.");
        Assert.IsFalse(lifetime.TryCleanup(_ => { }, _ => { }, _ => throw failure, out var errors));
        Assert.AreSame(failure, errors.Single());
        Assert.AreSame(player, lifetime.Player);
        Assert.IsTrue(lifetime.CleanupStarted);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => lifetime.LoadAsync(() => Task.CompletedTask));
        Assert.IsTrue(lifetime.TryCleanup(_ => Assert.Fail(), _ => Assert.Fail(),
            item => Assert.AreSame(player, item), out errors));
        Assert.AreEqual(0, errors.Count);
        Assert.IsNull(lifetime.Player);
    }

    [TestMethod]
    public async Task CombinedCleanupFailuresRemainObservableAndRetryable()
    {
        var lifetime = new PreviewPlayerLifetime<object>();
        await lifetime.LoadAsync(() => { lifetime.Own(new object()); return Task.CompletedTask; });
        var close = new InvalidOperationException("Synthetic close failure.");
        var dispose = new InvalidOperationException("Synthetic dispose failure.");
        Assert.IsFalse(lifetime.TryCleanup(_ => { }, _ => throw close, _ => throw dispose, out var errors));
        Assert.AreEqual(2, errors.Count);
        Assert.AreSame(close, errors[0]);
        Assert.AreSame(dispose, errors[1]);
        Assert.IsNotNull(lifetime.Player);
        Assert.IsTrue(lifetime.TryCleanup(_ => Assert.Fail(), _ => Assert.Fail(), _ => { }, out _));
    }

    [TestMethod]
    public async Task ReentrantCleanupCannotReleaseTheSamePlayerTwice()
    {
        var lifetime = new PreviewPlayerLifetime<object>();
        await lifetime.LoadAsync(() => { lifetime.Own(new object()); return Task.CompletedTask; });
        Assert.IsTrue(lifetime.TryCleanup(player =>
        {
            Assert.AreSame(player, lifetime.Player);
            Assert.IsFalse(lifetime.TryCleanup(_ => Assert.Fail(), _ => Assert.Fail(), _ => Assert.Fail(), out _));
        }, _ => { }, _ => { }, out var errors));
        Assert.AreEqual(0, errors.Count);
        Assert.IsNull(lifetime.Player);
    }
}
