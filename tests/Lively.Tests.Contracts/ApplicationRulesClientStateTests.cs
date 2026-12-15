using Lively.Grpc.Client;
using Lively.Models;
using Lively.Models.Enums;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class ApplicationRulesClientStateTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);
    private static List<ApplicationRulesModel> Seed() => [new("hidden", AppRules.ignore), new("visible", AppRules.pause)];
    private static Task Load(ApplicationRulesClientState state) => state.ReloadAsync(_ => Task.FromResult(Seed()));

    [TestMethod]
    public async Task EditPublishesOnlyAfterAcknowledgement()
    {
        var state = new ApplicationRulesClientState(Guard);
        await Load(state);
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = state.EditAsync(rules => { rules.Add(new("new", AppRules.pause)); return true; },
            async (rules, _) =>
            {
                Assert.AreEqual(3, rules.Count);
                entered.TrySetResult(true);
                await release.Task;
            });
        try
        {
            await entered.Task.WaitAsync(Guard);
            Assert.AreEqual(2, state.GetSnapshot().Count);
        }
        finally { release.TrySetResult(true); }
        var confirmed = await pending.WaitAsync(Guard);
        CollectionAssert.AreEqual(new[] { "hidden", "visible", "new" }, confirmed.Select(x => x.AppName).ToArray());
    }

    [TestMethod]
    public async Task FailedAcknowledgementRetainsPreviousSnapshot()
    {
        var state = new ApplicationRulesClientState(Guard);
        await Load(state);
        await Assert.ThrowsExactlyAsync<TimeoutException>(() => state.EditAsync(
            rules => { rules.Clear(); return true; }, (_, _) => Task.FromException(new TimeoutException())));
        Assert.AreEqual(2, state.GetSnapshot().Count);
        Assert.AreEqual(AppRules.ignore, state.GetSnapshot()[0].Rule);
    }

    [TestMethod]
    public async Task NoOpDoesNotInvokeTransportOrPublishCallbackChanges()
    {
        var state = new ApplicationRulesClientState(Guard);
        await Load(state);
        var confirmed = await state.EditAsync(rules => { rules.Clear(); return false; },
            (_, _) => throw new InvalidOperationException("No-op must not send."));
        Assert.AreEqual(2, confirmed.Count);
        Assert.AreEqual(2, state.GetSnapshot().Count);
    }

    [TestMethod]
    public async Task InputTransportAndReaderModelsAreDetached()
    {
        var state = new ApplicationRulesClientState(Guard);
        var seed = Seed();
        await state.ReloadAsync(_ => Task.FromResult(seed));
        seed[0].AppName = "changed";
        var input = new ApplicationRulesModel("new", AppRules.pause);
        var result = await state.EditAsync(rules => { rules.Add(input); return true; },
            (rules, _) => { rules[0].AppName = "transport"; rules.Clear(); return Task.CompletedTask; });
        input.AppName = "input";
        result[0].AppName = "reader";
        result.Clear();
        CollectionAssert.AreEqual(new[] { "hidden", "visible", "new" }, state.GetSnapshot().Select(x => x.AppName).ToArray());
    }

    [TestMethod]
    public async Task OverlappingEditsStartFromLatestAcknowledgedRules()
    {
        var state = new ApplicationRulesClientState(Guard);
        await Load(state);
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = state.EditAsync(rules => { rules.Add(new("first", AppRules.pause)); return true; },
            async (_, _) => { entered.TrySetResult(true); await release.Task; });
        await entered.Task.WaitAsync(Guard);
        var second = state.EditAsync(rules => { rules.Add(new("second", AppRules.pause)); return true; },
            (_, _) => Task.CompletedTask);
        try { Assert.IsFalse(second.IsCompleted); }
        finally { release.TrySetResult(true); }
        await Task.WhenAll(first, second).WaitAsync(Guard);
        CollectionAssert.AreEqual(new[] { "hidden", "visible", "first", "second" }, state.GetSnapshot().Select(x => x.AppName).ToArray());
    }

    [TestMethod]
    public async Task FailedReloadDoesNotReplaceConfirmedRules()
    {
        var state = new ApplicationRulesClientState(Guard);
        await Load(state);
        await Assert.ThrowsExactlyAsync<IOException>(() => state.ReloadAsync(_ => Task.FromException<List<ApplicationRulesModel>>(new IOException())));
        Assert.AreEqual(2, state.GetSnapshot().Count);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            state.SaveAsync((_, _) => throw new Exception("Blocked save must not send.")));
        await Load(state);
        await state.SaveAsync((rules, _) =>
        {
            Assert.AreEqual("hidden", rules[0].AppName);
            return Task.CompletedTask;
        });
    }

    [TestMethod]
    public async Task UnacknowledgedWriteBlocksFurtherEditsUntilReload()
    {
        var state = new ApplicationRulesClientState(Guard);
        await Load(state);
        await Assert.ThrowsExactlyAsync<TimeoutException>(() => state.EditAsync(
            rules => { rules.Clear(); return true; }, (_, _) => Task.FromException(new TimeoutException())));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            state.EditAsync(_ => throw new Exception("Blocked edit must not run."),
                (_, _) => throw new Exception("Blocked edit must not send.")));
        await state.ReloadAsync(_ => Task.FromResult(new List<ApplicationRulesModel> { new("server", AppRules.pause) }));
        var confirmed = await state.EditAsync(rules => { rules.Add(new("after", AppRules.pause)); return true; },
            (_, _) => Task.CompletedTask);
        CollectionAssert.AreEqual(new[] { "server", "after" }, confirmed.Select(x => x.AppName).ToArray());
    }
}
