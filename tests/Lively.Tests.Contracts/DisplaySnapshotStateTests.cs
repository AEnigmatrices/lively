using Lively.Grpc.Client;
using Lively.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Drawing;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class DisplaySnapshotStateTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);
    private static readonly Rectangle Bounds = new Rectangle(0, 0, 1920, 1080);

    private static Task Seed(DisplaySnapshotState state) =>
        state.RefreshAsync(() => Task.FromResult(new List<DisplayMonitor>
        {
            new DisplayMonitor { DeviceId = "old", IsPrimary = true }
        }), () => Task.FromResult(Bounds), CancellationToken.None);

    [TestMethod]
    public async Task PublishedMembershipRemainsStableAfterReplacement()
    {
        var state = new DisplaySnapshotState();
        var primary = new DisplayMonitor { DeviceId = "first", IsPrimary = true };
        var source = new List<DisplayMonitor> { primary, new DisplayMonitor { DeviceId = "second" } };
        await state.RefreshAsync(() => Task.FromResult(source), () => Task.FromResult(Bounds), CancellationToken.None);
        var old = state.Current;
        source.Clear();
        await Seed(state);
        Assert.AreEqual(2, old.Monitors.Count);
        Assert.AreSame(primary, old.Primary);
        Assert.AreEqual(Bounds, old.Bounds);
        Assert.AreEqual("old", state.Current.Primary!.DeviceId);
    }

    [TestMethod]
    public async Task PublicationWaitsForBothReads()
    {
        var state = new DisplaySnapshotState();
        await Seed(state);
        var old = state.Current;
        var pending = new TaskCompletionSource<Rectangle>(TaskCreationOptions.RunContinuationsAsynchronously);
        var updated = new Rectangle(-1280, 0, 3200, 1080);
        var refresh = state.RefreshAsync(() => Task.FromResult(new List<DisplayMonitor>()),
            () => pending.Task, CancellationToken.None);
        try
        {
            Assert.AreSame(old, state.Current);
            Assert.IsFalse(refresh.IsCompleted);
        }
        finally
        {
            pending.TrySetResult(updated);
            await refresh.WaitAsync(Guard);
        }
        Assert.AreEqual(0, state.Current.Monitors.Count);
        Assert.IsNull(state.Current.Primary);
        Assert.AreEqual(updated, state.Current.Bounds);
    }

    [TestMethod]
    public async Task FailedBoundsReadPreservesPriorSnapshot()
    {
        var state = new DisplaySnapshotState();
        await Seed(state);
        var old = state.Current;
        var failure = new TimeoutException("Synthetic bounds timeout.");
        var actual = await Assert.ThrowsExactlyAsync<TimeoutException>(() =>
            state.RefreshAsync(() => Task.FromResult(new List<DisplayMonitor>()),
                () => Task.FromException<Rectangle>(failure), CancellationToken.None));
        Assert.AreSame(failure, actual);
        Assert.AreSame(old, state.Current);
    }

    [TestMethod]
    public async Task CancellationBeforePublicationPreservesPriorSnapshot()
    {
        var state = new DisplaySnapshotState();
        await Seed(state);
        var old = state.Current;
        using var cancellation = new CancellationTokenSource();
        var pending = new TaskCompletionSource<Rectangle>(TaskCreationOptions.RunContinuationsAsynchronously);
        var refresh = state.RefreshAsync(() => Task.FromResult(new List<DisplayMonitor>()),
            () => pending.Task, cancellation.Token);
        cancellation.Cancel();
        pending.TrySetResult(Rectangle.Empty);
        try
        {
            await refresh.WaitAsync(Guard);
            Assert.Fail("Expected cancellation.");
        }
        catch (OperationCanceledException error)
        {
            Assert.AreEqual(cancellation.Token, error.CancellationToken);
        }
        Assert.AreSame(old, state.Current);
    }
}
