using Lively.UI.Shared.Helpers;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class SettingsSaveBoundaryTests
{
    [TestMethod]
    public void SuccessfulSaveRunsOnceWithoutFailure()
    {
        var calls = 0;
        var boundary = new SettingsSaveBoundary(() => calls++, _ => Assert.Fail("Unexpected failure."));
        Assert.IsTrue(boundary.TrySave());
        Assert.AreEqual(1, calls);
        Assert.IsNull(boundary.LastFailure);
    }

    [TestMethod]
    public void FailedSaveReportsOriginalExceptionWithoutRetry()
    {
        var calls = 0;
        var error = new TimeoutException();
        var logged = new List<Exception>();
        var notified = new List<Exception>();
        var boundary = new SettingsSaveBoundary(() => { calls++; throw error; }, logged.Add);
        boundary.SaveFailed += notified.Add;
        Assert.IsFalse(boundary.TrySave());
        Assert.AreEqual(1, calls);
        Assert.AreSame(error, boundary.LastFailure);
        CollectionAssert.AreEqual(new[] { error }, logged.ToArray());
        CollectionAssert.AreEqual(new[] { error }, notified.ToArray());
    }

    [TestMethod]
    public void QueuedSaveRunsOnlyWhenDispatcherInvokesCallback()
    {
        var calls = 0;
        Action? pending = null;
        var boundary = new SettingsSaveBoundary(() => calls++, _ => { });
        Assert.IsTrue(boundary.Queue(callback => { pending = callback; return true; }));
        Assert.AreEqual(0, calls);
        pending!();
        Assert.AreEqual(1, calls);
    }

    [TestMethod]
    public void QueuedFailureDoesNotEscapeDispatcherCallback()
    {
        var error = new InvalidOperationException();
        var boundary = new SettingsSaveBoundary(() => throw error, _ => { });
        Action? pending = null;
        Assert.IsTrue(boundary.Queue(callback => { pending = callback; return true; }));
        pending!();
        Assert.AreSame(error, boundary.LastFailure);
    }

    [TestMethod]
    public void RejectedOrThrowingDispatcherReportsFailureWithoutSaving()
    {
        var calls = 0;
        var errors = new List<Exception>();
        var boundary = new SettingsSaveBoundary(() => calls++, errors.Add);
        Assert.IsFalse(boundary.Queue(_ => false));
        Assert.IsInstanceOfType<InvalidOperationException>(boundary.LastFailure);
        var error = new ObjectDisposedException("dispatcher");
        Assert.IsFalse(boundary.Queue(_ => throw error));
        Assert.AreSame(error, boundary.LastFailure);
        Assert.AreEqual(0, calls);
        Assert.AreEqual(2, errors.Count);
    }

    [TestMethod]
    public void NotificationFailureDoesNotEscapeOrHideOtherListeners()
    {
        var original = new IOException();
        var reporting = new InvalidOperationException();
        var logged = new List<Exception>();
        var delivered = new List<Exception>();
        var boundary = new SettingsSaveBoundary(() => throw original, logged.Add);
        boundary.SaveFailed += _ => throw reporting;
        boundary.SaveFailed += delivered.Add;
        Assert.IsFalse(boundary.TrySave());
        Assert.AreSame(original, boundary.LastFailure);
        CollectionAssert.AreEqual(new Exception[] { original, reporting }, logged.ToArray());
        CollectionAssert.AreEqual(new[] { original }, delivered.ToArray());
    }

    [TestMethod]
    public void FailedLoggerDoesNotEscapeOrPreventNotification()
    {
        var error = new IOException();
        var delivered = new List<Exception>();
        var boundary = new SettingsSaveBoundary(() => throw error, _ => throw new Exception());
        boundary.SaveFailed += delivered.Add;
        Assert.IsFalse(boundary.TrySave());
        Assert.AreSame(error, boundary.LastFailure);
        Assert.AreEqual(1, delivered.Count);
    }
}
