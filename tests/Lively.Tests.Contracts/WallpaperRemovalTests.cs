using Lively.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class WallpaperRemovalTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    [TestMethod]
    public async Task ProcessRemovalReturnsBeforeBlockingOperationCompletes()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        // Dedicated caller lets the test detect accidental synchronous blocking
        // without hanging the test runner or requiring any native renderer.
        var invocation = Task.Factory.StartNew(() => WallpaperRemoval.RunAsync(true, () =>
        {
            entered.TrySetResult();
            release.Task.GetAwaiter().GetResult();
        }), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        try
        {
            await entered.Task.WaitAsync(Guard);
            var removal = await invocation.WaitAsync(Guard);
            Assert.IsFalse(removal.IsCompleted);
        }
        finally
        {
            release.TrySetResult();
            await invocation.Unwrap().WaitAsync(Guard);
        }
    }

    [TestMethod]
    public async Task NonProcessRemovalPreservesCallerThread()
    {
        var caller = Environment.CurrentManagedThreadId;
        int observed = 0;
        var removal = WallpaperRemoval.RunAsync(false, () => observed = Environment.CurrentManagedThreadId);
        Assert.IsTrue(removal.IsCompletedSuccessfully);
        Assert.AreEqual(caller, observed);
        await removal.WaitAsync(Guard);
    }

    [TestMethod]
    public async Task ProcessRemovalPropagatesFailure()
    {
        var expected = new InvalidOperationException("Synthetic removal failure.");
        var observed = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            WallpaperRemoval.RunAsync(true, () => throw expected).WaitAsync(Guard));
        Assert.AreSame(expected, observed);
    }
}
