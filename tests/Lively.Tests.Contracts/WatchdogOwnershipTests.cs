using System.Diagnostics;
using System.Text.Json;
using Lively.Core.Watchdog;
using Lively.Models;
using Lively.Services;
using Lively.Utility.Watchdog;
using Microsoft.Win32.SafeHandles;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class WatchdogOwnershipTests
{
    private static Process StartSyntheticChild() =>
        Process.Start(new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
            Arguments = "/d /c pause",
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            CreateNoWindow = true,
            UseShellExecute = false
        })!;

    private static SafeProcessHandle Transfer(Process child)
    {
        using var current = Process.GetCurrentProcess();
        return new SafeProcessHandle(WatchdogHandleTransfer.DuplicateFor(child, current, true), true);
    }

    private static void StopSyntheticChild(Process child)
    {
        if (!child.HasExited)
        {
            child.Kill();
            child.WaitForExit(5000);
        }
    }

    [TestMethod]
    public void WatchdogNameMatchesIdentityContract()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory, "Fixtures", "Identity", "installation-identity.json")));
        Assert.AreEqual(document.RootElement.GetProperty("executables").GetProperty("watchdog").GetString(),
            ForkIdentity.WatchdogExecutableName);
    }

    [TestMethod]
    public void CleanupTerminatesOnlyRegisteredChild()
    {
        using var registered = StartSyntheticChild();
        try
        {
            using var unrelated = StartSyntheticChild();
            try
            {
                using var owned = new OwnedProcessHandles();
                owned.Add(Guid.NewGuid(), Transfer(registered));
                owned.TerminateRemaining();
                Assert.IsTrue(registered.WaitForExit(5000));
                Assert.IsFalse(unrelated.HasExited);
            }
            finally { StopSyntheticChild(unrelated); }
        }
        finally { StopSyntheticChild(registered); }
    }

    [TestMethod]
    public void RemovedRegistrationDoesNotTerminateChild()
    {
        using var child = StartSyntheticChild();
        try
        {
            using var owned = new OwnedProcessHandles();
            var id = Guid.NewGuid();
            var handle = Transfer(child);
            owned.Add(id, handle);
            owned.Remove(id);
            Assert.IsTrue(handle.IsClosed);
            owned.TerminateRemaining();
            Assert.IsFalse(child.HasExited);
        }
        finally { StopSyntheticChild(child); }
    }

    [TestMethod]
    public void ClearReleasesHandlesWithoutTerminatingChild()
    {
        using var child = StartSyntheticChild();
        try
        {
            using var owned = new OwnedProcessHandles();
            var handle = Transfer(child);
            owned.Add(Guid.NewGuid(), handle);
            owned.Clear();
            Assert.IsTrue(handle.IsClosed);
            owned.TerminateRemaining();
            Assert.IsFalse(child.HasExited);
        }
        finally { StopSyntheticChild(child); }
    }

    [TestMethod]
    public void UiOwnershipDoesNotReleaseLiveOrUntrackedProcess()
    {
        using var main = StartSyntheticChild();
        try
        {
            using var widget = StartSyntheticChild();
            try
            {
                var ownership = new UiProcessOwnership();
                ownership.Track(main);
                int unregisterCount = 0;
                Assert.IsFalse(ownership.TryReleaseExited(main, _ => unregisterCount++));
                Assert.IsFalse(ownership.TryReleaseExited(widget, _ => unregisterCount++));
                Assert.AreEqual(0, unregisterCount);
                CollectionAssert.AreEqual(new[] { main }, ownership.Snapshot());
            }
            finally { StopSyntheticChild(widget); }
        }
        finally { StopSyntheticChild(main); }
    }

    [TestMethod]
    public void ExitedUiReleasesOnlyItsOwnRegistration()
    {
        using var main = StartSyntheticChild();
        try
        {
            using var widget = StartSyntheticChild();
            try
            {
                using var owned = new OwnedProcessHandles();
                var mainId = Guid.NewGuid();
                var widgetId = Guid.NewGuid();
                owned.Add(mainId, Transfer(main));
                owned.Add(widgetId, Transfer(widget));
                var ownership = new UiProcessOwnership();
                ownership.Track(main);
                ownership.Track(widget);
                StopSyntheticChild(main);
                Assert.IsTrue(ownership.TryReleaseExited(main, child =>
                {
                    Assert.AreSame(main, child);
                    owned.Remove(mainId);
                }));
                Assert.IsFalse(ownership.TryReleaseExited(main, _ => Assert.Fail("Duplicate release")));
                CollectionAssert.AreEqual(new[] { widget }, ownership.Snapshot());
                owned.TerminateRemaining();
                Assert.IsTrue(widget.WaitForExit(5000));
            }
            finally { StopSyntheticChild(widget); }
        }
        finally { StopSyntheticChild(main); }
    }

    [TestMethod]
    public void WallpaperRemovalLeavesUiWatchdogRegistrationIntact()
    {
        using var wallpaper = StartSyntheticChild();
        try
        {
            using var ui = StartSyntheticChild();
            try
            {
                using var owned = new OwnedProcessHandles();
                var wallpaperId = Guid.NewGuid();
                owned.Add(wallpaperId, Transfer(wallpaper));
                owned.Add(Guid.NewGuid(), Transfer(ui));
                owned.Remove(wallpaperId);
                owned.TerminateRemaining();
                Assert.IsTrue(ui.WaitForExit(5000));
                Assert.IsFalse(wallpaper.HasExited);
            }
            finally { StopSyntheticChild(ui); }
        }
        finally { StopSyntheticChild(wallpaper); }
    }

    [TestMethod]
    public void ReentrantUiReleaseDoesNotUnregisterTwice()
    {
        using var child = StartSyntheticChild();
        try
        {
            var ownership = new UiProcessOwnership();
            ownership.Track(child);
            StopSyntheticChild(child);
            int calls = 0;
            Assert.IsTrue(ownership.TryReleaseExited(child, item =>
            {
                calls++;
                Assert.AreSame(child, item);
                Assert.IsFalse(ownership.TryReleaseExited(item, unexpected =>
                    Assert.Fail("Reentrant unregister.")));
                Assert.IsTrue(ownership.Contains(item));
            }));
            Assert.AreEqual(1, calls);
            Assert.IsFalse(ownership.Contains(child));
        }
        finally { StopSyntheticChild(child); }
    }

    [TestMethod]
    public void UiUnregisterFailureRetainsOwnershipForRetry()
    {
        using var child = StartSyntheticChild();
        try
        {
            var ownership = new UiProcessOwnership();
            ownership.Track(child);
            StopSyntheticChild(child);
            var failure = new InvalidOperationException("Synthetic unregister failure.");
            var actual = Assert.ThrowsExactly<InvalidOperationException>(() =>
                ownership.TryReleaseExited(child, item => throw failure));
            Assert.AreSame(failure, actual);
            Assert.IsTrue(ownership.Contains(child));
            Assert.IsTrue(ownership.TryReleaseExited(child, item => Assert.AreSame(child, item)));
            Assert.IsFalse(ownership.Contains(child));
        }
        finally { StopSyntheticChild(child); }
    }
}
