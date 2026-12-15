using Lively.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class DesktopEventLifetimeTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    [TestMethod]
    public async Task SealCancelsQueuedEventsButJoinsAdmittedMutation()
    {
        using var gate = new SemaphoreSlim(1, 1);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var errors = new List<Exception>();
        var events = new DesktopEventLifetime((error, _) => errors.Add(error));
        int queued = 0;
        Assert.IsTrue(events.TryRun("active", token => DesktopMutationSequence.RunAsync(gate, () => release.Task, token)));
        Assert.AreEqual(0, gate.CurrentCount);
        for (int i = 0; i < 3; i++)
            Assert.IsTrue(events.TryRun("queued", token => DesktopMutationSequence.RunAsync(gate, () =>
            {
                queued++;
                return Task.CompletedTask;
            }, token)));
        var drain = events.SealAsync();
        try
        {
            Assert.IsFalse(drain.IsCompleted);
            Assert.AreSame(drain, events.SealAsync());
            Assert.IsFalse(events.TryRun("late", _ => Task.CompletedTask));
        }
        finally
        {
            release.TrySetResult();
            await drain.WaitAsync(Guard);
        }
        Assert.AreEqual(0, queued);
        Assert.AreEqual(0, errors.Count);
        Assert.AreEqual(1, gate.CurrentCount);
    }

    [TestMethod]
    public async Task SealCancelsQueuedEventsWithoutWaitingForUnrelatedGateOwner()
    {
        using var gate = new SemaphoreSlim(0, 1);
        var errors = new List<Exception>();
        var events = new DesktopEventLifetime((error, _) => errors.Add(error));
        int calls = 0;
        Assert.IsTrue(events.TryRun("queued", token => DesktopMutationSequence.RunIfAsync(gate,
            () => { calls++; return true; }, () => Task.CompletedTask, token)));
        await events.SealAsync().WaitAsync(Guard);
        Assert.AreEqual(0, calls);
        Assert.AreEqual(0, errors.Count);
        Assert.AreEqual(0, gate.CurrentCount);
        gate.Release();
    }

    [TestMethod]
    public async Task IndependentEventCompletionsAreAllJoined()
    {
        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var events = new DesktopEventLifetime((error, _) => Assert.Fail(error.ToString()));
        Assert.IsTrue(events.TryRun("first", _ => first.Task));
        Assert.IsTrue(events.TryRun("second", _ => second.Task));
        var drain = events.SealAsync();
        try
        {
            first.TrySetResult();
            Assert.IsFalse(drain.IsCompleted);
        }
        finally
        {
            first.TrySetResult();
            second.TrySetResult();
            await drain.WaitAsync(Guard);
        }
    }

    [TestMethod]
    public async Task EventFailureReportsSourceAndDoesNotPoisonLaterAdmission()
    {
        var failure = new InvalidOperationException("Synthetic handler failure.");
        var errors = new List<(Exception Error, string Source)>();
        var events = new DesktopEventLifetime((error, source) => errors.Add((error, source)));
        Assert.IsTrue(events.TryRun("display", _ => throw failure));
        Assert.AreEqual((failure, "display"), errors.Single());
        int calls = 0;
        Assert.IsTrue(events.TryRun("explorer", _ => { calls++; return Task.CompletedTask; }));
        await events.SealAsync().WaitAsync(Guard);
        Assert.AreEqual(1, calls);
    }

    [TestMethod]
    public async Task ShutdownJoinsEventLifetimeBeforeDesktopCleanup()
    {
        using var gate = new SemaphoreSlim(1, 1);
        var events = new DesktopEventLifetime((error, _) => Assert.Fail(error.ToString()));
        var lifetime = new DesktopMutationLifetime();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var order = new List<string>();
        Assert.IsTrue(events.TryRun("display", token => DesktopMutationSequence.RunAsync(gate, async () =>
        {
            order.Add("event");
            await release.Task;
            order.Add("finished");
        }, token)));
        var shutdown = lifetime.DrainAsync(gate, () => { _ = events.SealAsync(); },
            () =>
            {
                Assert.AreEqual(0, gate.CurrentCount);
                order.Add("cleanup");
                return Task.FromResult(true);
            }, CancellationToken.None, events.SealAsync);
        try { Assert.IsFalse(shutdown.IsCompleted); }
        finally
        {
            release.TrySetResult();
            Assert.IsTrue(await shutdown.WaitAsync(Guard));
        }
        CollectionAssert.AreEqual(new[] { "event", "finished", "cleanup" }, order);
    }

    [TestMethod]
    public async Task QueuedExitRefreshCanBeCancelledWithoutRetiringOtherMembership()
    {
        using var gate = new SemaphoreSlim(0, 1);
        var lifetime = new DesktopMutationLifetime();
        var exited = new object();
        var active = new List<object> { exited };
        using var cancel = new CancellationTokenSource();
        int calls = 0;
        var refresh = lifetime.RefreshExitedAsync(gate, active, exited, () => calls++, cancel.Token);
        cancel.Cancel();
        try { await refresh.WaitAsync(Guard); Assert.Fail("Expected cancellation."); }
        catch (OperationCanceledException) { }
        Assert.AreEqual(0, calls);
        Assert.AreSame(exited, active.Single());
        Assert.AreEqual(0, gate.CurrentCount);
        gate.Release();
    }
}
