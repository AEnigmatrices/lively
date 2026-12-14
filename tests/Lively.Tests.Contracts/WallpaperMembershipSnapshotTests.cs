using Lively.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class WallpaperMembershipSnapshotTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    [TestMethod]
    public void InitiallyEmptyAndRepublishingEmptyIsSafe()
    {
        var publisher = new WallpaperMembershipSnapshot<int>();
        Assert.AreEqual(0, publisher.Current.Count);
        publisher.Publish(new[] { 1 });
        publisher.Publish(Array.Empty<int>());
        Assert.AreEqual(0, publisher.Current.Count);
    }

    [TestMethod]
    public void SnapshotDoesNotFollowChangesToSourceOrLaterPublications()
    {
        var source = new List<int> { 1, 2 };
        var publisher = new WallpaperMembershipSnapshot<int>();
        publisher.Publish(source);
        var original = publisher.Current;
        source.Clear();
        source.Add(3);
        CollectionAssert.AreEqual(new[] { 1, 2 }, original.ToArray());
        CollectionAssert.AreEqual(new[] { 1, 2 }, publisher.Current.ToArray());
        publisher.Publish(source);
        CollectionAssert.AreEqual(new[] { 3 }, publisher.Current.ToArray());
        CollectionAssert.AreEqual(new[] { 1, 2 }, original.ToArray());
    }

    [TestMethod]
    public void ReadersCannotModifyPublishedMembership()
    {
        var publisher = new WallpaperMembershipSnapshot<int>();
        publisher.Publish(new[] { 1, 2 });
        var collection = (IList<int>)publisher.Current;
        Assert.ThrowsExactly<NotSupportedException>(() => collection[0] = 3);
        Assert.ThrowsExactly<NotSupportedException>(() => collection.Add(4));
        CollectionAssert.AreEqual(new[] { 1, 2 }, publisher.Current.ToArray());
    }

    [TestMethod]
    public async Task ConcurrentReadersObserveOnlyCompleteGroups()
    {
        var publisher = new WallpaperMembershipSnapshot<int>();
        publisher.Publish(new[] { 0, 0, 0 });
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var writer = Task.Run(async () =>
        {
            await start.Task;
            for (int i = 1; i <= 1000; i++)
                publisher.Publish(new[] { i, i, i });
        });
        var readers = Enumerable.Range(0, 4).Select(_ => Task.Run(async () =>
        {
            await start.Task;
            for (int i = 0; i < 1000; i++)
            {
                var snapshot = publisher.Current;
                Assert.AreEqual(3, snapshot.Count);
                Assert.IsTrue(snapshot.All(x => x == snapshot[0]));
            }
        })).ToArray();
        start.TrySetResult();
        await Task.WhenAll(readers.Append(writer)).WaitAsync(Guard);
        CollectionAssert.AreEqual(new[] { 1000, 1000, 1000 }, publisher.Current.ToArray());
    }

    [TestMethod]
    public async Task PartialRemovalPublishesRemainingOwnershipWithoutChangingOldSnapshot()
    {
        var active = new List<int> { 1, 2, 3 };
        var publisher = new WallpaperMembershipSnapshot<int>();
        publisher.Publish(active);
        var old = publisher.Current;
        var failure = new InvalidOperationException("Synthetic shutdown failure.");
        var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () =>
        {
            try
            {
                await WallpaperRemoval.RemoveActiveAsync(active, active.ToArray(), _ => { },
                    item => item == 2 ? Task.FromException(failure) : Task.CompletedTask);
            }
            finally
            {
                publisher.Publish(active);
            }
        });
        Assert.AreSame(failure, error);
        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, old.ToArray());
        CollectionAssert.AreEqual(new[] { 2 }, publisher.Current.ToArray());
    }
}
