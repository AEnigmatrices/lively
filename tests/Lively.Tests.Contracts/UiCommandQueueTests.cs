using Lively.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class UiCommandQueueTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    private sealed class TestWriter : StringWriter
    {
        internal Action<string?>? Write { get; set; }
        internal int DisposalCount;

        public override void WriteLine(string? value)
        {
            Write?.Invoke(value);
            base.WriteLine(value);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                Interlocked.Increment(ref DisposalCount);
            base.Dispose(disposing);
        }
    }

    [TestMethod]
    public async Task CommandsUseOneWriterInAdmissionOrder()
    {
        var values = new System.Collections.Concurrent.ConcurrentQueue<string?>();
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var writer = new TestWriter { Write = value =>
        {
            values.Enqueue(value);
            if (value == "third") done.TrySetResult();
        }};
        var queue = new UiCommandQueue(writer, error => Assert.Fail(error.ToString()));
        try
        {
            Assert.IsTrue(queue.TryEnqueue("first"));
            Assert.IsTrue(queue.TryEnqueue("second"));
            Assert.IsTrue(queue.TryEnqueue("third"));
            await done.Task.WaitAsync(Guard);
            CollectionAssert.AreEqual(new[] { "first", "second", "third" }, values.ToArray());
        }
        finally { Assert.IsNull(await queue.ReleaseAfterExit().WaitAsync(Guard)); }
        Assert.AreEqual(1, writer.DisposalCount);
    }

    [TestMethod]
    public async Task BlockedWriteDoesNotBlockAdmissionAndCapacityIsBounded()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var writer = new TestWriter { Write = value =>
        {
            entered.TrySetResult();
            release.Task.GetAwaiter().GetResult();
        }};
        var queue = new UiCommandQueue(writer, error => Assert.Fail(error.ToString()), capacity: 2);
        try
        {
            Assert.IsTrue(queue.TryEnqueue("in flight"));
            await entered.Task.WaitAsync(Guard);
            var admissions = await Task.Run(() => new[] {
                queue.TryEnqueue("one"), queue.TryEnqueue("two"), queue.TryEnqueue("overflow")
            }).WaitAsync(Guard);
            CollectionAssert.AreEqual(new[] { true, true, false }, admissions);
            Assert.AreEqual(2, await Task.Run(queue.StopAdmission).WaitAsync(Guard));
            Assert.IsFalse(queue.TryEnqueue("late"));
            Assert.IsFalse(queue.ReleaseAfterExit().IsCompleted);
            Assert.AreEqual(0, writer.DisposalCount);
        }
        finally
        {
            release.TrySetResult();
            Assert.IsNull(await queue.ReleaseAfterExit().WaitAsync(Guard));
        }
        Assert.AreEqual(1, writer.DisposalCount);
        Assert.AreEqual("in flight" + Environment.NewLine, writer.ToString());
    }

    [TestMethod]
    public async Task WriteFailureSealsQueueWithoutReplay()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var observed = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
        var failure = new IOException("Synthetic pipe fault.");
        int writes = 0;
        var writer = new TestWriter { Write = value =>
        {
            Interlocked.Increment(ref writes);
            entered.TrySetResult();
            release.Task.GetAwaiter().GetResult();
            throw failure;
        }};
        var queue = new UiCommandQueue(writer, error => observed.TrySetResult(error));
        try
        {
            Assert.IsTrue(queue.TryEnqueue("uncertain"));
            await entered.Task.WaitAsync(Guard);
            Assert.IsTrue(queue.TryEnqueue("discard"));
            release.TrySetResult();
            var error = await observed.Task.WaitAsync(Guard);
            Assert.AreSame(failure, error.InnerException);
            Assert.IsFalse(queue.TryEnqueue("late"));
            Assert.AreEqual(1, Volatile.Read(ref writes));
        }
        finally
        {
            release.TrySetResult();
            Assert.IsNull(await queue.ReleaseAfterExit().WaitAsync(Guard));
        }
    }

    [TestMethod]
    public async Task ReplacementQueueCannotReceivePreviousCommands()
    {
        var previous = new UiCommandQueue(new TestWriter(), error => Assert.Fail(error.ToString()));
        Assert.AreEqual(0, previous.StopAdmission());
        Assert.IsFalse(previous.TryEnqueue("old"));
        Assert.IsNull(await previous.ReleaseAfterExit().WaitAsync(Guard));
        var writer = new TestWriter();
        var delivered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        writer.Write = value => delivered.TrySetResult();
        var replacement = new UiCommandQueue(writer, error => Assert.Fail(error.ToString()));
        try
        {
            Assert.IsTrue(replacement.TryEnqueue("new"));
            await delivered.Task.WaitAsync(Guard);
        }
        finally { Assert.IsNull(await replacement.ReleaseAfterExit().WaitAsync(Guard)); }
        Assert.AreEqual("new" + Environment.NewLine, writer.ToString());
    }

    [TestMethod]
    public async Task ReleaseJoinsPumpFaultReportingEvenAfterWriterDisposal()
    {
        var reported = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseReport = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var failure = new IOException("Synthetic pipe failure.");
        var writer = new TestWriter { Write = _ => throw failure };
        var queue = new UiCommandQueue(writer, error =>
        {
            reported.TrySetResult();
            releaseReport.Task.GetAwaiter().GetResult();
        });
        try
        {
            Assert.IsTrue(queue.TryEnqueue("uncertain"));
            await reported.Task.WaitAsync(Guard);
            var release = queue.ReleaseAfterExit();
            Assert.AreSame(release, queue.ReleaseAfterExit());
            Assert.IsFalse(release.IsCompleted);
            Assert.IsFalse(queue.TryEnqueue("late"));
        }
        finally
        {
            releaseReport.TrySetResult();
            Assert.IsNull(await queue.ReleaseAfterExit().WaitAsync(Guard));
        }
        Assert.AreEqual(1, writer.DisposalCount);
    }
}
