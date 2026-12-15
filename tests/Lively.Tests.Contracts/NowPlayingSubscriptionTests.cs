using Lively.Common.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class NowPlayingSubscriptionTests
{
    private sealed class Source
    {
        internal int Attaches, Detaches;
    }

    private sealed class Harness
    {
        internal Source? Next;
        internal int ManagerAttaches, ManagerDetaches, Acquisitions;
        internal readonly NowPlayingSubscription<Source> Lifetime;
        internal Harness() => Lifetime = new(() => ManagerAttaches++, () => ManagerDetaches++,
            () => { Acquisitions++; return Next; }, source => source.Attaches++, source => source.Detaches++);
    }

    [TestMethod]
    public void StartAndStopAreIdempotentAndStoppedCallbacksAreRejected()
    {
        var h = new Harness { Next = new Source() };
        h.Lifetime.Refresh((_, _) => Assert.Fail("Not started."));
        Assert.IsTrue(h.Lifetime.Start());
        Assert.IsFalse(h.Lifetime.Start());
        h.Lifetime.Refresh((_, _) => { });
        h.Lifetime.Stop();
        h.Lifetime.Stop();
        h.Lifetime.Refresh((_, _) => Assert.Fail("Stopped."));
        h.Lifetime.Read(h.Next, (_, _) => Assert.Fail("Stopped source."));
        Assert.AreEqual(1, h.ManagerAttaches);
        Assert.AreEqual(1, h.ManagerDetaches);
        Assert.AreEqual(1, h.Acquisitions);
        Assert.AreEqual(1, h.Next.Detaches);
    }

    [TestMethod]
    public void ReplacingSourceDetachesOldAndRejectsItsCallback()
    {
        var first = new Source();
        var second = new Source();
        var h = new Harness { Next = first };
        h.Lifetime.Start();
        long old = -1, current = -1;
        h.Lifetime.Refresh((source, revision) => { Assert.AreSame(first, source); old = revision; });
        h.Next = second;
        h.Lifetime.Refresh((source, revision) => { Assert.AreSame(second, source); current = revision; });
        h.Lifetime.Read(first, (_, _) => Assert.Fail("Retired source."));
        h.Lifetime.Read(second, (source, revision) => Assert.AreEqual(current, revision));
        Assert.AreEqual(1, first.Detaches);
        Assert.AreEqual(1, second.Attaches);
        Assert.IsFalse(h.Lifetime.IsCurrent(old));
        Assert.IsTrue(h.Lifetime.IsCurrent(current));
    }

    [TestMethod]
    public void MissingSessionDetachesSourceAndPublishesNullUpdate()
    {
        var source = new Source();
        var h = new Harness { Next = source };
        h.Lifetime.Start();
        h.Lifetime.Refresh((_, _) => { });
        h.Next = null;
        int calls = 0;
        h.Lifetime.Refresh((item, revision) =>
        {
            Assert.IsNull(item);
            Assert.IsTrue(h.Lifetime.IsCurrent(revision));
            calls++;
        });
        h.Lifetime.Read(source, (_, _) => Assert.Fail("No session."));
        Assert.AreEqual(1, calls);
        Assert.AreEqual(1, source.Detaches);
    }

    [TestMethod]
    public void RestartInvalidatesPreviousRevisionAndReacquiresSource()
    {
        var h = new Harness { Next = new Source() };
        h.Lifetime.Start();
        long old = -1;
        h.Lifetime.Refresh((_, revision) => old = revision);
        h.Lifetime.Stop();
        Assert.IsFalse(h.Lifetime.IsCurrent(old));
        h.Lifetime.Start();
        h.Lifetime.Refresh((_, revision) => Assert.AreNotEqual(old, revision));
        Assert.IsFalse(h.Lifetime.IsCurrent(old));
        Assert.AreEqual(2, h.ManagerAttaches);
        Assert.AreEqual(2, h.Next.Attaches);
    }

    [TestMethod]
    public void FailedSourceAttachmentRollsBackAndAllowsNewRefresh()
    {
        var source = new Source();
        bool fail = true;
        var lifetime = new NowPlayingSubscription<Source>(() => { }, () => { },
            () => source, item =>
            {
                item.Attaches++;
                if (fail) throw new IOException("Synthetic attach failure.");
            }, item => item.Detaches++);
        lifetime.Start();
        Assert.ThrowsExactly<IOException>(() => lifetime.Refresh((_, _) => Assert.Fail("Failed attach.")));
        lifetime.Read(source, (_, _) => Assert.Fail("Unowned source."));
        Assert.AreEqual(1, source.Detaches);
        fail = false;
        lifetime.Refresh((item, _) => Assert.AreSame(source, item));
        lifetime.Stop();
        Assert.AreEqual(2, source.Detaches);
    }
}
