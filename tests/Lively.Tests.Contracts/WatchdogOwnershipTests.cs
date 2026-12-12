using System.Diagnostics;
using System.Text.Json;
using Lively.Core.Watchdog;
using Lively.Models;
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
}
