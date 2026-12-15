using Lively.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class UiWriterReleaseTrackerTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    [TestMethod]
    public async Task DrainJoinsReleasesFromEarlierAndCurrentFrontendGenerations()
    {
        var tracker = new UiWriterReleaseTracker();
        var old = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var current = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        tracker.Track(old.Task);
        tracker.Track(Task.FromResult<Exception?>(null));
        tracker.Track(current.Task);
        var drain = tracker.DrainAsync();
        try
        {
            current.TrySetResult(null);
            Assert.IsFalse(drain.IsCompleted);
        }
        finally
        {
            current.TrySetResult(null);
            old.TrySetResult(null);
            await drain.WaitAsync(Guard);
        }
        await tracker.DrainAsync().WaitAsync(Guard);
    }

    [TestMethod]
    public async Task CompletedDisposalFailureRemainsObservableAfterLaterSuccessfulRelease()
    {
        var tracker = new UiWriterReleaseTracker();
        var failure = new IOException("Synthetic historical writer disposal failure.");
        tracker.Track(Task.FromResult<Exception?>(failure));
        tracker.Track(Task.FromResult<Exception?>(null));
        Assert.AreSame(failure, await Assert.ThrowsExactlyAsync<IOException>(() => tracker.DrainAsync().WaitAsync(Guard)));
    }

    [TestMethod]
    public async Task FaultedReleaseIsObservedButDoesNotAbandonOtherPendingReleases()
    {
        var tracker = new UiWriterReleaseTracker();
        var failure = new IOException("Synthetic release task fault.");
        var release = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        tracker.Track(Task.FromException<Exception?>(failure));
        tracker.Track(release.Task);
        var drain = tracker.DrainAsync();
        try { Assert.IsFalse(drain.IsCompleted); }
        finally { release.TrySetResult(null); }
        Assert.AreSame(failure, await Assert.ThrowsExactlyAsync<IOException>(() => drain.WaitAsync(Guard)));
    }
}
