using Lively.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class ApplicationShutdownSequenceTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    [TestMethod]
    public async Task DrainStopsAdmissionAndWaitsForExistingMutation()
    {
        using var gate = new SemaphoreSlim(1, 1);
        var lifetime = new DesktopMutationLifetime();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var existing = DesktopMutationSequence.RunAsync(gate, () => release.Task);
        int stops = 0, cleanups = 0;
        var drain = lifetime.DrainAsync(gate, () => stops++, () =>
        {
            Assert.AreEqual(0, gate.CurrentCount);
            cleanups++;
            return Task.FromResult(true);
        }, CancellationToken.None);
        var repeated = lifetime.DrainAsync(gate, () => stops++, () =>
        {
            cleanups++;
            return Task.FromResult(true);
        }, CancellationToken.None);
        try
        {
            Assert.IsTrue(lifetime.IsStopping);
            Assert.AreEqual(1, stops);
            Assert.AreEqual(0, cleanups);
            Assert.IsFalse(drain.IsCompleted);
            Assert.IsFalse(repeated.IsCompleted);
        }
        finally
        {
            release.TrySetResult();
            await Task.WhenAll(existing, drain, repeated).WaitAsync(Guard);
        }
        Assert.IsTrue(await drain);
        Assert.IsTrue(await repeated);
        Assert.AreEqual(1, cleanups);
        Assert.AreEqual(1, gate.CurrentCount);
    }

    [TestMethod]
    public async Task CancellationBeforeGateEntryDoesNotStartCleanup()
    {
        using var gate = new SemaphoreSlim(0, 1);
        using var cancellation = new CancellationTokenSource();
        var lifetime = new DesktopMutationLifetime();
        int cleanups = 0;
        var drain = lifetime.DrainAsync(gate, () => { }, () =>
        {
            cleanups++;
            return Task.FromResult(true);
        }, cancellation.Token);
        cancellation.Cancel();
        try
        {
            await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () =>
            {
                try { await drain.WaitAsync(Guard); }
                catch (OperationCanceledException error) { throw new OperationCanceledException(error.Message, error); }
            });
        }
        finally { gate.Release(); }
        Assert.AreEqual(0, cleanups);
        Assert.AreEqual(1, gate.CurrentCount);
    }

    [TestMethod]
    public async Task DrainFailureReleasesGateAndSharesFailure()
    {
        using var gate = new SemaphoreSlim(1, 1);
        var lifetime = new DesktopMutationLifetime();
        var failure = new InvalidOperationException("Synthetic cleanup failure.");
        var drain = lifetime.DrainAsync(gate, () => { },
            () => Task.FromException<bool>(failure), CancellationToken.None);
        var first = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => drain.WaitAsync(Guard));
        var second = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            lifetime.DrainAsync(gate, () => throw new Exception("Unexpected stop."),
                () => Task.FromResult(true), CancellationToken.None).WaitAsync(Guard));
        Assert.AreSame(failure, first);
        Assert.AreSame(failure, second);
        Assert.AreEqual(1, gate.CurrentCount);
    }

    [TestMethod]
    public async Task ServicesDisposedOnlyAfterDrainAndTransportComplete()
    {
        var drain = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var transport = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var order = new List<string>();
        var shutdown = ApplicationShutdownSequence.RunAsync(_ => drain.Task, () => transport.Task,
            () => order.Add("dispose"), Guard, _ => order.Add("failure"), () => order.Add("shutdown"));
        try
        {
            Assert.IsFalse(shutdown.IsCompleted);
            drain.TrySetResult(true);
            Assert.IsFalse(shutdown.IsCompleted);
            Assert.AreEqual(0, order.Count);
        }
        finally
        {
            drain.TrySetResult(true);
            transport.TrySetResult();
            await shutdown.WaitAsync(Guard);
        }
        CollectionAssert.AreEqual(new[] { "dispose", "shutdown" }, order);
    }

    [TestMethod]
    public async Task FailedDrainSkipsServiceDisposalButStillShutsDown()
    {
        var order = new List<string>();
        await ApplicationShutdownSequence.RunAsync(_ => Task.FromResult(false),
            () => Task.CompletedTask, () => order.Add("dispose"), Guard,
            _ => order.Add("failure"), () => order.Add("shutdown")).WaitAsync(Guard);
        CollectionAssert.AreEqual(new[] { "failure", "shutdown" }, order);
    }

    [TestMethod]
    public async Task DrainTimeoutCancelsQueuedWorkAndSkipsServiceDisposal()
    {
        var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var order = new List<string>();
        CancellationToken observed = default;
        await ApplicationShutdownSequence.RunAsync(token =>
        {
            observed = token;
            return pending.Task;
        }, () => Task.CompletedTask, () => order.Add("dispose"),
            TimeSpan.Zero, _ => order.Add("failure"), () => order.Add("shutdown")).WaitAsync(Guard);
        Assert.IsTrue(observed.IsCancellationRequested);
        CollectionAssert.AreEqual(new[] { "failure", "shutdown" }, order);
        pending.TrySetResult(true);
    }
}
