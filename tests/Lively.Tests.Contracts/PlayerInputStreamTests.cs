using System.Diagnostics;
using Lively.Core.Wallpapers;
using Lively.Core.Watchdog;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class PlayerInputStreamTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    private sealed class RecordingWriter : StringWriter
    {
        internal Action<string?>? OnWrite { get; set; }
        internal Exception? DisposeFailure { get; set; }
        internal int DisposalCount;

        public override void WriteLine(string? value)
        {
            OnWrite?.Invoke(value);
            base.WriteLine(value);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                Interlocked.Increment(ref DisposalCount);
            base.Dispose(disposing);
            if (disposing && DisposeFailure != null)
                throw DisposeFailure;
        }
    }

    [TestMethod]
    public async Task OwnsWriterAndSealsExactlyOnce()
    {
        var input = new PlayerInputStream(_ => { });
        var writer = new RecordingWriter();
        input.Attach(writer);
        Assert.IsTrue(input.TryWriteLine("command", () => true));
        Assert.AreEqual("command" + Environment.NewLine, writer.ToString());
        Assert.IsFalse(input.TryWriteLine("rejected", () => false));
        var released = input.Seal();
        Assert.AreSame(released, input.Seal());
        Assert.IsNull(await released.WaitAsync(Guard));
        Assert.AreEqual(1, writer.DisposalCount);
        Assert.IsFalse(input.TryWriteLine("late", () => true));
    }

    [TestMethod]
    public async Task SealBeforeAttachReleasesWithoutAllocating()
    {
        var input = new PlayerInputStream(_ => { });
        Assert.IsNull(await input.Seal().WaitAsync(Guard));
        using var writer = new StringWriter();
        Assert.ThrowsExactly<InvalidOperationException>(() => input.Attach(writer));
        Assert.IsFalse(input.TryWriteLine("late", () => true));
    }

    [TestMethod]
    public async Task SealDoesNotWaitForActiveWriteOrDisposeConcurrently()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var writer = new RecordingWriter
        {
            OnWrite = _ => { entered.TrySetResult(); resume.Task.GetAwaiter().GetResult(); }
        };
        var input = new PlayerInputStream(_ => { });
        input.Attach(writer);
        var write = Task.Run(() => input.TryWriteLine("in flight", () => true));
        try
        {
            await entered.Task.WaitAsync(Guard);
            // Guard the synchronous Seal invocation independently of the blocked writer.
            var sealedTask = await Task.Factory.StartNew(() => input.Seal()).WaitAsync(Guard);
            Assert.IsFalse(sealedTask.IsCompleted);
            Assert.AreEqual(0, writer.DisposalCount);
        }
        finally
        {
            resume.TrySetResult();
            await write.WaitAsync(Guard);
        }
        Assert.IsNull(await input.Seal().WaitAsync(Guard));
        Assert.AreEqual(1, writer.DisposalCount);
        Assert.IsFalse(input.TryWriteLine("late", () => true));
    }

    [TestMethod]
    public async Task WriteFailureStillAllowsDisposal()
    {
        var error = new IOException("Synthetic write failure.");
        var writer = new RecordingWriter { OnWrite = _ => throw error };
        var input = new PlayerInputStream(_ => { });
        input.Attach(writer);
        Assert.AreSame(error, Assert.ThrowsExactly<IOException>(() => input.TryWriteLine("command", () => true)));
        Assert.IsNull(await input.Seal().WaitAsync(Guard));
        Assert.AreEqual(1, writer.DisposalCount);
    }

    [TestMethod]
    public async Task DisposalFailureIsReportedAsValue()
    {
        var error = new IOException("Synthetic disposal failure.");
        Exception? observed = null;
        var input = new PlayerInputStream(failure => observed = failure);
        var writer = new RecordingWriter { DisposeFailure = error };
        input.Attach(writer);
        Assert.AreSame(error, await input.Seal().WaitAsync(Guard));
        Assert.AreSame(error, observed);
        Assert.AreEqual(1, writer.DisposalCount);
    }

    [TestMethod]
    public async Task AcquiredSyntheticChildWriterIsReleasedAfterConfirmedExit()
    {
        using var child = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                Arguments = "/d /c pause",
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                CreateNoWindow = true,
                UseShellExecute = false
            }
        };
        Assert.IsTrue(child.Start());
        using var shutdown = OwnedProcessShutdown.Capture(child);
        var writer = child.StandardInput;
        var input = new PlayerInputStream(_ => { });
        input.Attach(writer);
        try
        {
            Assert.AreEqual(OwnedShutdownOutcome.GracefulExit,
                await shutdown.StopAsync(3000, 2000,
                    () => input.TryWriteLine("", () => true)).WaitAsync(Guard));
            Assert.IsTrue(child.HasExited);
        }
        finally
        {
            await shutdown.StopAsync(0, 5000).WaitAsync(Guard);
            Assert.IsNull(await input.Seal().WaitAsync(Guard));
        }
        Assert.ThrowsExactly<ObjectDisposedException>(() => writer.WriteLine("late"));
    }
    [TestMethod]
    public async Task TrackerJoinsAcquiredWritersAcrossPlayerGenerations()
    {
        var tracker = new PlayerInputReleaseTracker();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var retired = new PlayerInputStream(_ => { }) { ReleaseTracker = tracker };
        var active = new PlayerInputStream(_ => { }) { ReleaseTracker = tracker };
        var neverStarted = new PlayerInputStream(_ => { }) { ReleaseTracker = tracker };
        retired.Attach(new RecordingWriter
        {
            OnWrite = _ => { entered.TrySetResult(); resume.Task.GetAwaiter().GetResult(); }
        });
        active.Attach(new RecordingWriter());
        var write = Task.Run(() => retired.TryWriteLine("in flight", () => true));
        try
        {
            await entered.Task.WaitAsync(Guard);
            var retirement = retired.Seal();
            Assert.IsFalse(retirement.IsCompleted);
            Assert.IsNull(await active.Seal().WaitAsync(Guard));
            var drain = tracker.DrainAsync();
            Assert.IsFalse(drain.IsCompleted);
            resume.TrySetResult();
            await drain.WaitAsync(Guard);
            Assert.IsNull(await retirement.WaitAsync(Guard));
        }
        finally
        {
            resume.TrySetResult();
            await write.WaitAsync(Guard);
            await retired.Seal().WaitAsync(Guard);
            await active.Seal().WaitAsync(Guard);
            GC.KeepAlive(neverStarted);
        }
    }

    [TestMethod]
    public async Task TrackerRetainsHistoricalDisposalFailure()
    {
        var tracker = new PlayerInputReleaseTracker();
        var error = new IOException("Synthetic historical player writer failure.");
        var retired = new PlayerInputStream(_ => { }) { ReleaseTracker = tracker };
        retired.Attach(new RecordingWriter { DisposeFailure = error });
        Assert.AreSame(error, await retired.Seal().WaitAsync(Guard));
        var current = new PlayerInputStream(_ => { }) { ReleaseTracker = tracker };
        current.Attach(new RecordingWriter());
        Assert.IsNull(await current.Seal().WaitAsync(Guard));
        Assert.AreSame(error, await Assert.ThrowsExactlyAsync<IOException>(
            () => tracker.DrainAsync().WaitAsync(Guard)));
    }

}
