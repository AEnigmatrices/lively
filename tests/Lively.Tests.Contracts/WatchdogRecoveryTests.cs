using System.Diagnostics;
using System.Globalization;
using Lively.Core.Watchdog;
using Lively.Utility.Watchdog;
using Microsoft.Win32.SafeHandles;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class WatchdogRecoveryTests
{
    private static Process StartChild() => Process.Start(new ProcessStartInfo
    {
        FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
        Arguments = "/d /c pause",
        RedirectStandardInput = true,
        RedirectStandardOutput = true,
        CreateNoWindow = true,
        UseShellExecute = false
    })!;

    private static void StopChild(Process child)
    {
        if (!child.HasExited)
        {
            child.Kill();
            Assert.IsTrue(child.WaitForExit(5000));
        }
    }

    [TestMethod]
    public void ReplayUsesRetainedHandleAfterFirstRegistrationIsDisposed()
    {
        using var child = StartChild();
        try
        {
            using var registration = new WatchdogRegistration(child);
            using var current = Process.GetCurrentProcess();
            using (var first = new OwnedProcessHandles())
                Assert.IsTrue(first.Add(registration.Id, new SafeProcessHandle(registration.TransferTo(current), true)));

            Assert.IsTrue(registration.IsAlive);
            using var replacement = new OwnedProcessHandles();
            Assert.IsTrue(replacement.Add(registration.Id, new SafeProcessHandle(registration.TransferTo(current), true)));
            replacement.TerminateRemaining();
            Assert.IsTrue(child.WaitForExit(5000));
            Assert.IsFalse(registration.IsAlive);
        }
        finally { StopChild(child); }
    }

    [TestMethod]
    public void ProtocolAcknowledgesOnlyAppliedRegistration()
    {
        using var child = StartChild();
        try
        {
            using var registration = new WatchdogRegistration(child);
            using var current = Process.GetCurrentProcess();
            using var owned = new OwnedProcessHandles();
            string id = registration.Id.ToString("N");
            string handle = registration.TransferTo(current).ToInt64().ToString(CultureInfo.InvariantCulture);
            Assert.AreEqual("ADDED " + id, WatchdogCommands.Apply("ADD " + id + " " + handle, owned));
            Assert.AreEqual("REJECTED", WatchdogCommands.Apply("ADD invalid", owned));
            Assert.AreEqual("REMOVED " + id, WatchdogCommands.Apply("RMV " + id, owned));
            owned.TerminateRemaining();
            Assert.IsFalse(child.HasExited);
        }
        finally { StopChild(child); }
    }

    [TestMethod]
    public void ExchangeRequiresExactAcknowledgement()
    {
        using var input = new StringWriter();
        using var output = new StringReader("ADDED expected\n");
        WatchdogExchange.Require(input, output, "ADD test", "ADDED expected", TimeSpan.FromSeconds(2));
        Assert.AreEqual("ADD test" + Environment.NewLine, input.ToString());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("ADDED different")]
    [DataRow("REJECTED")]
    public void MissingOrWrongAcknowledgementFails(string response)
    {
        using var input = new StringWriter();
        using var output = new StringReader(response);
        Assert.ThrowsExactly<IOException>(() =>
            WatchdogExchange.Require(input, output, "ADD test", "ADDED expected", TimeSpan.FromSeconds(2)));
    }

    private sealed class SilentReader : TextReader
    {
        internal readonly TaskCompletionSource<string?> Reply = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override Task<string?> ReadLineAsync() => Reply.Task;
    }

    [TestMethod]
    public void SilentWatchdogTimesOut()
    {
        using var input = new StringWriter();
        using var output = new SilentReader();
        try
        {
            Assert.ThrowsExactly<TimeoutException>(() =>
                WatchdogExchange.Require(input, output, "ADD test", "ADDED expected", TimeSpan.FromMilliseconds(100)));
        }
        finally { output.Reply.TrySetResult(null); }
    }
}
