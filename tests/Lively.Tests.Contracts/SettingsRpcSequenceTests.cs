using Lively.Grpc.Client;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class SettingsRpcSequenceTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    private static TaskCompletionSource<bool> Signal() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    [TestMethod]
    public async Task SameDocumentRequestsDoNotOverlap()
    {
        var sequence = new SettingsRpcSequence(Guard);
        var entered = Signal();
        var release = Signal();
        var nextEntered = Signal();
        var first = sequence.RunAsync(async _ =>
        {
            entered.TrySetResult(true);
            await release.Task;
        });
        await entered.Task.WaitAsync(Guard);
        var second = sequence.RunAsync(_ =>
        {
            nextEntered.TrySetResult(true);
            return Task.CompletedTask;
        });
        try { Assert.IsFalse(nextEntered.Task.IsCompleted); }
        finally
        {
            release.TrySetResult(true);
            await Task.WhenAll(first, second).WaitAsync(Guard);
        }
        Assert.IsTrue(nextEntered.Task.IsCompletedSuccessfully);
    }

    [TestMethod]
    public async Task SeparateDocumentsMayProceedIndependently()
    {
        var settings = new SettingsRpcSequence(Guard);
        var rules = new SettingsRpcSequence(Guard);
        var release = Signal();
        var first = settings.RunAsync(_ => release.Task);
        try
        {
            await rules.RunAsync(_ => Task.CompletedTask).WaitAsync(Guard);
            Assert.IsFalse(first.IsCompleted);
        }
        finally
        {
            release.TrySetResult(true);
            await first.WaitAsync(Guard);
        }
    }

    [TestMethod]
    public async Task QueuedTimeoutDoesNotInvokeOperationOrLeakAdmission()
    {
        var sequence = new SettingsRpcSequence(TimeSpan.FromMilliseconds(250));
        var release = Signal();
        var first = sequence.RunAsync(_ => release.Task);
        var invoked = false;
        try
        {
            await Assert.ThrowsExactlyAsync<TimeoutException>(() => sequence.RunAsync(_ =>
            {
                invoked = true;
                return Task.CompletedTask;
            })).WaitAsync(Guard);
            Assert.IsFalse(invoked);
        }
        finally
        {
            release.TrySetResult(true);
            await first.WaitAsync(Guard);
        }
        await sequence.RunAsync(_ => Task.CompletedTask).WaitAsync(Guard);
    }

    [TestMethod]
    public async Task FailureReleasesAdmissionAndPreservesError()
    {
        var sequence = new SettingsRpcSequence(Guard);
        var failure = new InvalidOperationException("Synthetic RPC failure.");
        var observed = await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => sequence.RunAsync(_ => Task.FromException(failure)));
        Assert.AreSame(failure, observed);
        await sequence.RunAsync(_ => Task.CompletedTask).WaitAsync(Guard);
    }

    [TestMethod]
    public async Task AdmissionPassesPositiveRemainingBudget()
    {
        var sequence = new SettingsRpcSequence(Guard);
        await sequence.RunAsync(remaining =>
        {
            Assert.IsTrue(remaining > TimeSpan.Zero);
            Assert.IsTrue(remaining <= Guard);
            return Task.CompletedTask;
        });
    }

    [TestMethod]
    public void NonPositiveBudgetIsRejected()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SettingsRpcSequence(TimeSpan.Zero));
    }
}
