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
}
