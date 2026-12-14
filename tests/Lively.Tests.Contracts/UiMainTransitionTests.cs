using Lively.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class UiMainTransitionTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    [TestMethod]
    public async Task RestartReservationSharesCompletionUntilReplacementDecision()
    {
        var transition = new UiMainTransition();
        Assert.IsTrue(transition.TryBegin(true, out var first));
        Assert.IsTrue(transition.IsActive);
        Assert.IsTrue(transition.RestartRequested);
        Assert.IsFalse(transition.TryBegin(true, out var second));
        Assert.AreSame(first, second);
        Assert.AreSame(first, transition.Completion);
        Assert.IsFalse(first.IsCompleted);
        transition.Complete();
        await first.WaitAsync(Guard);
        Assert.IsFalse(transition.IsActive);
        Assert.IsFalse(transition.RestartRequested);
    }

    [TestMethod]
    public async Task CloseSuppressesAdmittedRestartAndLaterDuplicateCannotRestoreIt()
    {
        var transition = new UiMainTransition();
        Assert.IsTrue(transition.TryBegin(true, out var first));
        Assert.IsFalse(transition.TryBegin(false, out var close));
        Assert.AreSame(first, close);
        Assert.IsFalse(transition.RestartRequested);
        Assert.IsFalse(transition.TryBegin(true, out var laterRestart));
        Assert.AreSame(first, laterRestart);
        Assert.IsFalse(transition.RestartRequested);
        transition.Complete();
        await Task.WhenAll(first, close, laterRestart).WaitAsync(Guard);
    }

    [TestMethod]
    public async Task CloseReservationRefusesConcurrentRestartButAllowsLaterAdmission()
    {
        var transition = new UiMainTransition();
        Assert.IsTrue(transition.TryBegin(false, out var first));
        Assert.IsFalse(transition.TryBegin(true, out var joined));
        Assert.AreSame(first, joined);
        Assert.IsFalse(transition.RestartRequested);
        transition.Complete();
        await first.WaitAsync(Guard);
        Assert.IsTrue(transition.TryBegin(true, out var next));
        Assert.AreNotSame(first, next);
        Assert.IsTrue(transition.RestartRequested);
        transition.Complete();
        await next.WaitAsync(Guard);
    }

    [TestMethod]
    public async Task ShutdownCanJoinOutsideGateWhileAdmittedStopIsPending()
    {
        var gate = new object();
        var transition = new UiMainTransition();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stop = Task.Run(async () =>
        {
            lock (gate)
                Assert.IsTrue(transition.TryBegin(true, out _));
            entered.TrySetResult();
            await release.Task;
            lock (gate)
                transition.Complete();
        });
        try
        {
            await entered.Task.WaitAsync(Guard);
            var join = await Task.Factory.StartNew(() =>
            {
                lock (gate)
                {
                    Assert.IsTrue(transition.IsActive);
                    return transition.Completion;
                }
            }).WaitAsync(Guard);
            Assert.IsFalse(join.IsCompleted);
            release.TrySetResult();
            await Task.WhenAll(stop, join).WaitAsync(Guard);
        }
        finally { release.TrySetResult(); }
    }
}
