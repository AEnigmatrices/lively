using Lively.ViewModels;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class PreviewDialogStateTests
{
    [TestMethod]
    public void IdleCancellationClosesOnlyOnce()
    {
        using var stop = new CancellationTokenSource();
        var state = new PreviewDialogState(stop.Token);
        stop.Cancel();
        Assert.IsTrue(state.CancellationRequested);
        Assert.IsTrue(state.TryCancel());
        Assert.IsFalse(state.TryCancel());
        Assert.IsFalse(state.TryBeginSave());
    }

    [TestMethod]
    public void PreCancelledTokenPreventsSaveAdmission()
    {
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        var state = new PreviewDialogState(stop.Token);
        Assert.IsFalse(state.TryBeginSave());
        Assert.IsTrue(state.TryCancel());
    }

    [TestMethod]
    public void CancellationDoesNotCloseActiveSave()
    {
        using var stop = new CancellationTokenSource();
        var state = new PreviewDialogState(stop.Token);
        Assert.IsTrue(state.TryBeginSave());
        stop.Cancel();
        Assert.IsFalse(state.TryCancel());
        Assert.IsFalse(state.TryBeginSave());
        Assert.AreEqual(true, state.FinishSave(true));
    }

    [TestMethod]
    public void CommittedSaveWinsOverCancellation()
    {
        using var stop = new CancellationTokenSource();
        var state = new PreviewDialogState(stop.Token);
        Assert.IsTrue(state.TryBeginSave());
        stop.Cancel();
        Assert.AreEqual(true, state.FinishSave(true));
        Assert.IsFalse(state.TryCancel());
    }

    [TestMethod]
    public void FailedSaveWithCancellationClosesUnsuccessfully()
    {
        using var stop = new CancellationTokenSource();
        var state = new PreviewDialogState(stop.Token);
        Assert.IsTrue(state.TryBeginSave());
        stop.Cancel();
        Assert.IsFalse(state.TryCancel());
        Assert.AreEqual(false, state.FinishSave(false));
        Assert.IsFalse(state.TryBeginSave());
    }

    [TestMethod]
    public void FailedSaveWithoutCancellationAllowsAnotherAttempt()
    {
        var state = new PreviewDialogState(CancellationToken.None);
        Assert.IsTrue(state.TryBeginSave());
        Assert.IsNull(state.FinishSave(false));
        Assert.IsTrue(state.TryBeginSave());
        Assert.AreEqual(true, state.FinishSave(true));
    }

    [TestMethod]
    public void ClosedDialogIgnoresStaleCancellation()
    {
        using var stop = new CancellationTokenSource();
        var state = new PreviewDialogState(stop.Token);
        state.MarkClosed();
        stop.Cancel();
        Assert.IsFalse(state.TryCancel());
        Assert.IsFalse(state.TryBeginSave());
    }
}
