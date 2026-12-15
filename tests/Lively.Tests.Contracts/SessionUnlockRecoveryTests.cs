using Lively.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class SessionUnlockRecoveryTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    private sealed class OneShotClock : TimeProvider
    {
        internal bool Created;
        internal bool Disposed;
        public override ITimer CreateTimer(TimerCallback callback, object? state,
            TimeSpan dueTime, TimeSpan period)
        {
            Assert.AreEqual(TimeSpan.FromSeconds(1), dueTime);
            Assert.AreEqual(Timeout.InfiniteTimeSpan, period);
            Created = true;
            return new TimerHandle(this);
        }

        private sealed class TimerHandle(OneShotClock clock) : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;
            public void Dispose() => clock.Disposed = true;
            public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
        }
    }

    [TestMethod]
    public async Task SealCancelsSettlingDelayWithoutEnteringMutationGate()
    {
        using var gate = new SemaphoreSlim(1, 1);
        var clock = new OneShotClock();
        var errors = new List<Exception>();
        var owner = new SessionUnlockRecovery(errors.Add);
        int calls = 0;
        Assert.IsTrue(owner.TrySchedule(token => SessionUnlockRecovery.RecoverAsync(
            gate, () => true, () => true, () => { calls++; return Task.CompletedTask; }, token, clock)));
        Assert.IsTrue(clock.Created);
        Assert.AreEqual(1, gate.CurrentCount);
        await owner.SealAsync().WaitAsync(Guard);
        Assert.IsTrue(clock.Disposed);
        Assert.AreEqual(0, calls);
        Assert.AreEqual(0, errors.Count);
        Assert.IsFalse(owner.TrySchedule(_ => Task.CompletedTask));
    }

    [TestMethod]
    public async Task SealCancelsQueuedMutationWithoutWaitingForGateOwner()
    {
        using var gate = new SemaphoreSlim(0, 1);
        var errors = new List<Exception>();
        var owner = new SessionUnlockRecovery(errors.Add);
        int calls = 0;
        Assert.IsTrue(owner.TrySchedule(token => SessionUnlockRecovery.RecoverAsync(
            gate, () => false, () => true, () => { calls++; return Task.CompletedTask; }, token)));
        await owner.SealAsync().WaitAsync(Guard);
        Assert.AreEqual(0, calls);
        Assert.AreEqual(0, errors.Count);
        Assert.AreEqual(0, gate.CurrentCount);
        gate.Release();
    }

    [TestMethod]
    public async Task ShutdownJoinsAdmittedRecoveryBeforeAcquiringMutationGate()
    {
        using var gate = new SemaphoreSlim(1, 1);
        var errors = new List<Exception>();
        var owner = new SessionUnlockRecovery(errors.Add);
        var lifetime = new DesktopMutationLifetime();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var order = new List<string>();
        Assert.IsTrue(owner.TrySchedule(token => SessionUnlockRecovery.RecoverAsync(
            gate, () => false, () => true, async () =>
            {
                order.Add("recover");
                entered.TrySetResult();
                await release.Task;
                order.Add("recovered");
            }, token)));
        await entered.Task.WaitAsync(Guard);
        var shutdown = lifetime.DrainAsync(gate, () => { _ = owner.SealAsync(); },
            () =>
            {
                Assert.AreEqual(0, gate.CurrentCount);
                order.Add("cleanup");
                return Task.FromResult(true);
            }, CancellationToken.None, owner.SealAsync);
        try
        {
            Assert.IsFalse(shutdown.IsCompleted);
            Assert.IsFalse(owner.TrySchedule(_ => Task.CompletedTask));
            Assert.AreSame(owner.SealAsync(), owner.SealAsync());
        }
        finally
        {
            release.TrySetResult();
            Assert.IsTrue(await shutdown.WaitAsync(Guard));
        }
        CollectionAssert.AreEqual(new[] { "recover", "recovered", "cleanup" }, order);
        Assert.AreEqual(0, errors.Count);
        Assert.AreEqual(1, gate.CurrentCount);
    }

    [TestMethod]
    public async Task OverlappingUnlocksCoalesceAndFailureAllowsLaterAdmission()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var failure = new InvalidOperationException("Synthetic recovery fault.");
        var errors = new List<Exception>();
        var owner = new SessionUnlockRecovery(errors.Add);
        // A synchronous fault finishes its reservation before returning.
        Assert.IsTrue(owner.TrySchedule(_ => throw failure));
        Assert.AreSame(failure, errors.Single());
        Assert.IsTrue(owner.TrySchedule(_ => release.Task));
        try
        {
            Assert.IsFalse(owner.TrySchedule(_ => throw new InvalidOperationException("Duplicate unlock.")));
        }
        finally
        {
            var drain = owner.SealAsync();
            Assert.IsFalse(drain.IsCompleted);
            release.TrySetResult();
            await drain.WaitAsync(Guard);
        }
        Assert.AreEqual(1, errors.Count);
    }

    [TestMethod]
    public async Task RecoveryRechecksEligibilityOnlyAfterGateAcquisition()
    {
        using var gate = new SemaphoreSlim(0, 1);
        bool eligible = true;
        int checks = 0, calls = 0;
        var recovery = SessionUnlockRecovery.RecoverAsync(gate, () => false,
            () => { checks++; return eligible; }, () => { calls++; return Task.CompletedTask; },
            CancellationToken.None);
        Assert.AreEqual(0, checks);
        eligible = false;
        gate.Release();
        await recovery.WaitAsync(Guard);
        Assert.AreEqual(1, checks);
        Assert.AreEqual(0, calls);
        Assert.AreEqual(1, gate.CurrentCount);
    }
}
