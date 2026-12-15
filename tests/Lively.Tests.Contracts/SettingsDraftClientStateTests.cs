using Lively.Grpc.Client;
using Lively.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class SettingsDraftClientStateTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);
    private static TaskCompletionSource<bool> Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static Task Load(SettingsDraftClientState state, int volume = 25) =>
        state.ReloadAsync(_ => Task.FromResult(new SettingsModel { AudioVolumeGlobal = volume }));
    private static int Capture(SettingsModel draft) => draft.AudioVolumeGlobal;

    [TestMethod]
    public async Task SaveCapturesEditableDraftBeforeWaitingForAdmission()
    {
        var state = new SettingsDraftClientState(Guard);
        await Load(state);
        var entered = Signal();
        var release = Signal();
        var first = state.SaveAsync(Capture, async (_, _) =>
        {
            entered.TrySetResult(true);
            await release.Task;
        });
        await entered.Task.WaitAsync(Guard);
        state.Current.AudioVolumeGlobal = 42;
        var observed = -1;
        var second = state.SaveAsync(Capture, (value, _) =>
        {
            observed = value;
            return Task.CompletedTask;
        });
        state.Current.AudioVolumeGlobal = 99;
        try { Assert.IsFalse(second.IsCompleted); }
        finally { release.TrySetResult(true); }
        await Task.WhenAll(first, second).WaitAsync(Guard);
        Assert.AreEqual(42, observed);
        Assert.AreEqual(99, state.Current.AudioVolumeGlobal);
    }

    [TestMethod]
    public async Task UnacknowledgedSaveBlocksWritesUntilSuccessfulReload()
    {
        var state = new SettingsDraftClientState(Guard);
        await Load(state);
        var draft = state.Current;
        draft.AudioVolumeGlobal = 42;
        await Assert.ThrowsExactlyAsync<TimeoutException>(() =>
            state.SaveAsync(Capture, (_, _) => Task.FromException(new TimeoutException())));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            state.SaveAsync(Capture, (_, _) => throw new Exception("Blocked save must not send.")));
        Assert.AreSame(draft, state.Current);
        Assert.AreEqual(42, state.Current.AudioVolumeGlobal);
        await Load(state, 55);
        await state.SaveAsync(Capture, (value, _) =>
        {
            Assert.AreEqual(55, value);
            return Task.CompletedTask;
        });
    }

    [TestMethod]
    public async Task QueuedRequestFromReplacedDraftIsRejected()
    {
        var state = new SettingsDraftClientState(Guard);
        await Load(state);
        var entered = Signal();
        var release = new TaskCompletionSource<SettingsModel>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reload = state.ReloadAsync(_ =>
        {
            entered.TrySetResult(true);
            return release.Task;
        });
        await entered.Task.WaitAsync(Guard);
        var old = state.Current;
        var queued = state.SaveAsync(Capture, (_, _) => throw new Exception("Stale request must not send."));
        release.TrySetResult(new SettingsModel { AudioVolumeGlobal = 77 });
        await reload.WaitAsync(Guard);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => queued).WaitAsync(Guard);
        Assert.AreNotSame(old, state.Current);
        Assert.AreEqual(77, state.Current.AudioVolumeGlobal);
        await state.SaveAsync(Capture, (_, _) => Task.CompletedTask);
    }

    [TestMethod]
    public async Task FailedReloadRetainsDraftButRevokesSaveAdmission()
    {
        var state = new SettingsDraftClientState(Guard);
        await Load(state);
        var old = state.Current;
        await Assert.ThrowsExactlyAsync<IOException>(() =>
            state.ReloadAsync(_ => Task.FromException<SettingsModel>(new IOException())));
        Assert.AreSame(old, state.Current);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            state.SaveAsync(Capture, (_, _) => throw new Exception("Blocked save must not send.")));
    }

    [TestMethod]
    public async Task FailedCaptureDoesNotRevokeAdmission()
    {
        var state = new SettingsDraftClientState(Guard);
        await Load(state);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            state.SaveAsync<int>(_ => throw new InvalidOperationException(), (_, _) => Task.CompletedTask));
        await state.SaveAsync(Capture, (_, _) => Task.CompletedTask);
    }

    [TestMethod]
    public async Task SaveBeforeInitialLoadIsRejected()
    {
        var state = new SettingsDraftClientState(Guard);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            state.SaveAsync(Capture, (_, _) => throw new Exception("Unloaded save must not send.")));
    }

    [TestMethod]
    public async Task ReloadPublishesNewDraftIdentityEvenWhenSourceIsReused()
    {
        var state = new SettingsDraftClientState(Guard);
        var source = new SettingsModel { AudioVolumeGlobal = 25 };
        await state.ReloadAsync(_ => Task.FromResult(source));
        var original = state.Current;
        await state.ReloadAsync(_ => Task.FromResult(source));
        Assert.AreNotSame(original, state.Current);
        Assert.AreEqual(25, state.Current.AudioVolumeGlobal);
    }
}
