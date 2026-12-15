using Lively.Core.Watchdog;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class WatchdogTransportTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    private sealed class Writer : StringWriter
    {
        internal int Disposals;
        internal Exception? Failure;

        protected override void Dispose(bool disposing)
        {
            if (disposing) Interlocked.Increment(ref Disposals);
            base.Dispose(disposing);
            if (disposing && Failure != null) throw Failure;
        }
    }

    private sealed class Reader : TextReader
    {
        internal readonly TaskCompletionSource<string?> Response =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource Entered =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Disposals;
        internal Exception? Failure;

        public override Task<string?> ReadLineAsync()
        {
            Entered.TrySetResult();
            return Response.Task;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) Interlocked.Increment(ref Disposals);
            base.Dispose(disposing);
            if (disposing && Failure != null) throw Failure;
        }
    }

    [TestMethod]
    public async Task TimedOutExchangeRetainsBothStreamsUntilActualReadSettles()
    {
        var writer = new Writer();
        var reader = new Reader();
        var transport = new WatchdogTransport(writer, reader);
        // Zero timeout is deterministic because the response is held.
        Assert.ThrowsExactly<TimeoutException>(() =>
            transport.Require("SYNTHETIC", "ACK", TimeSpan.Zero));
        try
        {
            await reader.Entered.Task.WaitAsync(Guard);
            var retirement = transport.Retire();
            Assert.AreSame(retirement, transport.Retire());
            Assert.IsFalse(retirement.IsCompleted);
            Assert.AreEqual(0, writer.Disposals);
            Assert.AreEqual(0, reader.Disposals);
            Assert.ThrowsExactly<InvalidOperationException>(() =>
                transport.Require("SECOND", "ACK", Guard));
        }
        finally
        {
            reader.Response.TrySetResult("ACK");
            Assert.IsNull(await transport.Retire().WaitAsync(Guard));
        }
        Assert.AreEqual(1, writer.Disposals);
        Assert.AreEqual(1, reader.Disposals);
    }

    [TestMethod]
    public async Task MismatchRejectsReuseButAllowsBothStreamsToRetire()
    {
        var writer = new Writer();
        var reader = new Reader();
        reader.Response.TrySetResult("WRONG");
        var transport = new WatchdogTransport(writer, reader);
        Assert.ThrowsExactly<IOException>(() => transport.Require("SYNTHETIC", "ACK", Guard));
        Assert.ThrowsExactly<InvalidOperationException>(() => transport.Require("SECOND", "ACK", Guard));
        Assert.IsNull(await transport.Retire().WaitAsync(Guard));
        Assert.AreEqual(1, writer.Disposals);
        Assert.AreEqual(1, reader.Disposals);
    }

    [TestMethod]
    public async Task RetireAttemptsBothDisposalsAndPreservesBothFailures()
    {
        var inputError = new IOException("Synthetic input disposal failure.");
        var outputError = new IOException("Synthetic output disposal failure.");
        var writer = new Writer { Failure = inputError };
        var reader = new Reader { Failure = outputError };
        var transport = new WatchdogTransport(writer, reader);
        var failure = await transport.Retire().WaitAsync(Guard);
        Assert.IsInstanceOfType<AggregateException>(failure);
        CollectionAssert.AreEquivalent(new Exception[] { inputError, outputError },
            ((AggregateException)failure!).InnerExceptions.ToArray());
        Assert.AreEqual(1, writer.Disposals);
        Assert.AreEqual(1, reader.Disposals);
    }

    [TestMethod]
    public async Task HistoricalRetirementFailureDoesNotAbandonOtherGenerations()
    {
        var tracker = new WatchdogTransportRetirements();
        var error = new IOException("Synthetic historical transport disposal failure.");
        var first = new WatchdogTransport(new Writer { Failure = error }, new Reader());
        var secondReader = new Reader();
        var second = new WatchdogTransport(new Writer(), secondReader);
        var firstRelease = first.Retire();
        tracker.Track(firstRelease);
        Assert.AreSame(error, await firstRelease.WaitAsync(Guard));
        Assert.ThrowsExactly<TimeoutException>(() => second.Require("SYNTHETIC", "ACK", TimeSpan.Zero));
        tracker.Track(second.Retire());
        var drain = tracker.DrainAsync();
        try
        {
            await secondReader.Entered.Task.WaitAsync(Guard);
            Assert.IsFalse(drain.IsCompleted);
        }
        finally { secondReader.Response.TrySetException(new IOException("Synthetic late pipe fault.")); }
        Assert.AreSame(error, await Assert.ThrowsExactlyAsync<IOException>(() => drain.WaitAsync(Guard)));
        Assert.AreEqual(1, secondReader.Disposals);
    }
}
