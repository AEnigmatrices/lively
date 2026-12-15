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

    [TestMethod]
    public async Task ScreensaverDrainPrecedesDisposalAndUnblocksDesktopDrain()
    {
        var screenEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var desktopDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var order = new List<string>();
        var shutdown = ApplicationShutdownSequence.RunAsync(async token =>
        {
            await screenEntered.Task.WaitAsync(token);
            desktopDone.TrySetResult();
            return true;
        }, () => Task.CompletedTask, () => order.Add("dispose"), Guard,
            error => order.Add("failure"), () => order.Add("shutdown"), () =>
            {
                screenEntered.TrySetResult();
                return release.Task;
            });
        try
        {
            await desktopDone.Task.WaitAsync(Guard);
            Assert.IsFalse(shutdown.IsCompleted);
            Assert.AreEqual(0, order.Count);
        }
        finally
        {
            release.TrySetResult();
            await shutdown.WaitAsync(Guard);
        }
        CollectionAssert.AreEqual(new[] { "dispose", "shutdown" }, order);
    }

    [TestMethod]
    public async Task FailedScreensaverDrainDoesNotSkipDesktopOrDisposeServices()
    {
        var order = new List<string>();
        var failure = new InvalidOperationException("Synthetic screen drain fault.");
        Exception? observed = null;
        await ApplicationShutdownSequence.RunAsync(token =>
        {
            order.Add("desktop");
            return Task.FromResult(true);
        }, () => Task.CompletedTask, () => order.Add("dispose"), Guard,
            error => { observed = error; order.Add("failure"); }, () => order.Add("shutdown"),
            () => throw failure).WaitAsync(Guard);
        Assert.AreSame(failure, observed);
        CollectionAssert.AreEqual(new[] { "desktop", "failure", "shutdown" }, order);
    }

    [TestMethod]
    public async Task PendingScreensaverDrainUsesExistingShutdownBudget()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var order = new List<string>();
        try
        {
            await ApplicationShutdownSequence.RunAsync(token => Task.FromResult(true), () => Task.CompletedTask,
                () => order.Add("dispose"), TimeSpan.Zero, error =>
                {
                    Assert.IsInstanceOfType<TimeoutException>(error);
                    order.Add("failure");
                }, () => order.Add("shutdown"), () => release.Task).WaitAsync(Guard);
            CollectionAssert.AreEqual(new[] { "failure", "shutdown" }, order);
        }
        finally { release.TrySetResult(); }
    }

    [TestMethod]
    public async Task ConcurrentShutdownFaultsAreReportedTogetherOnce()
    {
        var desktopFailure = new InvalidOperationException("Synthetic desktop fault.");
        var transportFailure = new InvalidOperationException("Synthetic transport fault.");
        var screenFailure = new InvalidOperationException("Synthetic screen fault.");
        var reports = new List<Exception>();
        var order = new List<string>();
        await ApplicationShutdownSequence.RunAsync(
            token => Task.FromException<bool>(desktopFailure),
            () => Task.FromException(transportFailure),
            () => order.Add("dispose"), Guard,
            error => { reports.Add(error); order.Add("failure"); },
            () => order.Add("shutdown"), () => Task.FromException(screenFailure)).WaitAsync(Guard);
        Assert.AreEqual(1, reports.Count);
        Assert.IsInstanceOfType<AggregateException>(reports[0]);
        CollectionAssert.AreEquivalent(new Exception[] { desktopFailure, transportFailure, screenFailure },
            ((AggregateException)reports[0]).InnerExceptions.ToArray());
        CollectionAssert.AreEqual(new[] { "failure", "shutdown" }, order);
    }

    [TestMethod]
    public async Task TimeoutStillReportsAllLateFaults()
    {
        var desktop = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var screen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var desktopFailure = new InvalidOperationException("Synthetic late desktop fault.");
        var screenFailure = new InvalidOperationException("Synthetic late screen fault.");
        var lateReport = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reports = new System.Collections.Concurrent.ConcurrentQueue<Exception>();
        int disposals = 0, shutdowns = 0;
        try
        {
            await ApplicationShutdownSequence.RunAsync(token => desktop.Task, () => Task.CompletedTask,
                () => disposals++, TimeSpan.Zero, error =>
                {
                    reports.Enqueue(error);
                    if (error is not TimeoutException)
                        lateReport.TrySetResult(error);
                }, () => shutdowns++, () => screen.Task).WaitAsync(Guard);
            Assert.AreEqual(1, reports.Count);
            Assert.IsInstanceOfType<TimeoutException>(reports.Single());
            Assert.AreEqual(0, disposals);
            Assert.AreEqual(1, shutdowns);

            desktop.TrySetException(desktopFailure);
            screen.TrySetException(screenFailure);
            var late = await lateReport.Task.WaitAsync(Guard);
            Assert.IsInstanceOfType<AggregateException>(late);
            CollectionAssert.AreEquivalent(new Exception[] { desktopFailure, screenFailure },
                ((AggregateException)late).InnerExceptions.ToArray());
            Assert.AreEqual(2, reports.Count);
            Assert.AreEqual(0, disposals);
            Assert.AreEqual(1, shutdowns);
        }
        finally
        {
            desktop.TrySetResult(true);
            screen.TrySetResult();
        }
    }

    [TestMethod]
    public async Task UiDrainMustCompleteBeforeDisposal()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var order = new List<string>();
        var shutdown = ApplicationShutdownSequence.RunAsync(token => Task.FromResult(true),
            () => Task.CompletedTask, () => order.Add("dispose"), Guard,
            error => order.Add("failure"), () => order.Add("shutdown"),
            drainUi: () => release.Task);
        try
        {
            Assert.IsFalse(shutdown.IsCompleted);
            Assert.AreEqual(0, order.Count);
        }
        finally
        {
            release.TrySetResult();
            await shutdown.WaitAsync(Guard);
        }
        CollectionAssert.AreEqual(new[] { "dispose", "shutdown" }, order);
    }

    [TestMethod]
    public async Task UiDrainFailurePreventsDisposalAndOtherDrainsStillRun()
    {
        var failure = new InvalidOperationException("Synthetic UI drain fault.");
        var order = new List<string>();
        Exception? observed = null;
        await ApplicationShutdownSequence.RunAsync(token =>
        {
            order.Add("desktop");
            return Task.FromResult(true);
        }, () => { order.Add("transport"); return Task.CompletedTask; },
            () => order.Add("dispose"), Guard,
            error => { observed = error; order.Add("failure"); }, () => order.Add("shutdown"),
            () => { order.Add("screensaver"); return Task.CompletedTask; },
            () => throw failure).WaitAsync(Guard);
        Assert.AreSame(failure, observed);
        CollectionAssert.AreEqual(new[] { "screensaver", "desktop", "transport", "failure", "shutdown" }, order);
    }

    [TestMethod]
    public async Task PendingUiDrainUsesCombinedShutdownBudget()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var order = new List<string>();
        try
        {
            await ApplicationShutdownSequence.RunAsync(token => Task.FromResult(true),
                () => Task.CompletedTask, () => order.Add("dispose"), TimeSpan.Zero,
                error =>
                {
                    Assert.IsInstanceOfType<TimeoutException>(error);
                    order.Add("failure");
                }, () => order.Add("shutdown"), drainUi: () => release.Task).WaitAsync(Guard);
            CollectionAssert.AreEqual(new[] { "failure", "shutdown" }, order);
        }
        finally { release.TrySetResult(); }
    }

    [TestMethod]
    public async Task WatchdogRecoveryDrainMustCompleteBeforeDisposal()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var order = new List<string>();
        var shutdown = ApplicationShutdownSequence.RunAsync(token => Task.FromResult(true),
            () => Task.CompletedTask, () => order.Add("dispose"), Guard,
            error => order.Add("failure"), () => order.Add("shutdown"),
            drainWatchdogRecovery: () => release.Task);
        try
        {
            Assert.IsFalse(shutdown.IsCompleted);
            Assert.AreEqual(0, order.Count);
        }
        finally
        {
            release.TrySetResult();
            await shutdown.WaitAsync(Guard);
        }
        CollectionAssert.AreEqual(new[] { "dispose", "shutdown" }, order);
    }

    [TestMethod]
    public async Task PendingWatchdogRecoveryUsesCombinedShutdownBudget()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var order = new List<string>();
        try
        {
            await ApplicationShutdownSequence.RunAsync(token => Task.FromResult(true),
                () => Task.CompletedTask, () => order.Add("dispose"), TimeSpan.Zero,
                error =>
                {
                    Assert.IsInstanceOfType<TimeoutException>(error);
                    order.Add("failure");
                }, () => order.Add("shutdown"), drainWatchdogRecovery: () => release.Task).WaitAsync(Guard);
            CollectionAssert.AreEqual(new[] { "failure", "shutdown" }, order);
        }
        finally { release.TrySetResult(); }
    }

    [TestMethod]
    public async Task PlaybackSourceCleanupFailurePreventsDependencyDisposal()
    {
        var failure = new InvalidOperationException("Synthetic playback source cleanup fault.");
        var order = new List<string>();
        Exception? observed = null;
        await ApplicationShutdownSequence.RunAsync(token =>
        {
            order.Add("desktop");
            return Task.FromResult(true);
        }, () => Task.CompletedTask, () => order.Add("dispose"), Guard,
            error => { observed = error; order.Add("failure"); }, () => order.Add("shutdown"),
            drainPlayback: () => throw failure).WaitAsync(Guard);
        Assert.AreSame(failure, observed);
        CollectionAssert.AreEqual(new[] { "desktop", "failure", "shutdown" }, order);
    }
    [TestMethod]
    public async Task PlayerInputDrainFollowsOwnerAttemptsAndPrecedesServiceDisposal()
    {
        var desktop = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var screen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var order = new List<string>();
        var shutdown = ApplicationShutdownSequence.RunAsync(_ => desktop.Task,
            () => Task.CompletedTask, () => order.Add("dispose"), Guard,
            _ => order.Add("failure"), () => order.Add("shutdown"),
            drainScreensaver: () => screen.Task, drainPlayerInput: () =>
            {
                entered.TrySetResult();
                return release.Task;
            });
        try
        {
            desktop.TrySetResult(true);
            Assert.IsFalse(entered.Task.IsCompleted);
            screen.TrySetResult();
            await entered.Task.WaitAsync(Guard);
            Assert.IsFalse(shutdown.IsCompleted);
            Assert.AreEqual(0, order.Count);
        }
        finally
        {
            desktop.TrySetResult(true);
            screen.TrySetResult();
            release.TrySetResult();
            await shutdown.WaitAsync(Guard);
        }
        CollectionAssert.AreEqual(new[] { "dispose", "shutdown" }, order);
    }

    [TestMethod]
    public async Task PlayerInputDrainFailureAndOwnerFailureAreBothPreserved()
    {
        var ownerFailure = new InvalidOperationException("Synthetic owner fault.");
        var writerFailure = new IOException("Synthetic player writer fault.");
        var reports = new List<Exception>();
        int disposals = 0, shutdowns = 0;
        await ApplicationShutdownSequence.RunAsync(
            _ => Task.FromException<bool>(ownerFailure), () => Task.CompletedTask,
            () => disposals++, Guard, reports.Add, () => shutdowns++,
            drainPlayerInput: () => Task.FromException(writerFailure)).WaitAsync(Guard);
        Assert.AreEqual(0, disposals);
        Assert.AreEqual(1, shutdowns);
        Assert.AreEqual(1, reports.Count);
        Assert.IsInstanceOfType<AggregateException>(reports[0]);
        CollectionAssert.AreEquivalent(new Exception[] { ownerFailure, writerFailure },
            ((AggregateException)reports[0]).InnerExceptions.ToArray());
    }

    [TestMethod]
    public async Task PendingPlayerInputDrainUsesCombinedBudget()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var order = new List<string>();
        try
        {
            await ApplicationShutdownSequence.RunAsync(_ => Task.FromResult(true),
                () => Task.CompletedTask, () => order.Add("dispose"), TimeSpan.Zero,
                error =>
                {
                    Assert.IsInstanceOfType<TimeoutException>(error);
                    order.Add("failure");
                }, () => order.Add("shutdown"),
                drainPlayerInput: () => release.Task).WaitAsync(Guard);
            CollectionAssert.AreEqual(new[] { "failure", "shutdown" }, order);
        }
        finally { release.TrySetResult(); }
    }

    [TestMethod]
    public async Task WatchdogTransportDrainFollowsOwnersWithoutWaitingForPlayerInput()
    {
        var owner = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var input = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var transport = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var order = new List<string>();
        var shutdown = ApplicationShutdownSequence.RunAsync(_ => owner.Task,
            () => Task.CompletedTask, () => order.Add("dispose"), Guard,
            _ => order.Add("failure"), () => order.Add("shutdown"),
            drainPlayerInput: () => input.Task, drainWatchdogTransport: () =>
            {
                entered.TrySetResult();
                return transport.Task;
            });
        try
        {
            Assert.IsFalse(entered.Task.IsCompleted);
            owner.TrySetResult(true);
            await entered.Task.WaitAsync(Guard);
            Assert.IsFalse(shutdown.IsCompleted);
            Assert.AreEqual(0, order.Count);
        }
        finally
        {
            owner.TrySetResult(true);
            transport.TrySetResult();
            input.TrySetResult();
            await shutdown.WaitAsync(Guard);
        }
        CollectionAssert.AreEqual(new[] { "dispose", "shutdown" }, order);
    }

    [TestMethod]
    public async Task WatchdogTransportFailurePreventsDisposalEvenAfterOwnerFailure()
    {
        var owner = new IOException("Synthetic owner failure.");
        var transport = new InvalidOperationException("Synthetic retirement failure.");
        var reports = new List<Exception>();
        int disposals = 0, shutdowns = 0;
        await ApplicationShutdownSequence.RunAsync(_ => Task.FromException<bool>(owner),
            () => Task.CompletedTask, () => disposals++, Guard, reports.Add, () => shutdowns++,
            drainWatchdogTransport: () => Task.FromException(transport)).WaitAsync(Guard);
        Assert.AreEqual(0, disposals);
        Assert.AreEqual(1, shutdowns);
        Assert.AreEqual(1, reports.Count);
        Assert.IsInstanceOfType<AggregateException>(reports[0]);
        CollectionAssert.AreEquivalent(new Exception[] { owner, transport },
            ((AggregateException)reports[0]).InnerExceptions.ToArray());
    }

}
