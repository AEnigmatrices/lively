using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Lively.Common.Services;
using Lively.Grpc.Client;
using Lively.Grpc.Common.Proto.Update;
using Lively.Models.Services;
using Lively.RPC;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class DisabledUpdaterTests
{
    [TestMethod]
    public void ServiceStartAndStopLeaveNoReleaseState()
    {
        var updater = new GithubUpdaterService();
        int events = 0;
        updater.UpdateChecked += (_, _) => events++;
        updater.Start();
        updater.Stop();
        Assert.AreEqual(AppUpdateStatus.notchecked, updater.Status);
        Assert.AreEqual(0, events);
        Assert.IsNull(updater.LastCheckUri);
        Assert.IsNull(updater.LastCheckFileName);
        Assert.IsNull(updater.LastCheckVersion);
        Assert.AreEqual(DateTime.MinValue, updater.LastCheckTime);
    }

    [TestMethod]
    public async Task ServiceCheckIsRejected()
    {
        var updater = new GithubUpdaterService();
        await Assert.ThrowsExactlyAsync<NotSupportedException>(() => updater.CheckUpdate(0));
        Assert.AreEqual(AppUpdateStatus.notchecked, updater.Status);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task NeitherReleaseChannelCanBeQueried(bool beta)
    {
        await Assert.ThrowsExactlyAsync<NotSupportedException>(() => new GithubUpdaterService().GetLatestRelease(beta));
    }

    [TestMethod]
    public async Task ClientIsInertWithoutCoreConnection()
    {
        using var client = new AppUpdaterClient();
        Assert.AreEqual(AppUpdateStatus.notchecked, client.Status);
        Assert.IsNull(client.LastCheckUri);
        Assert.IsNull(client.LastCheckFileName);
        await Assert.ThrowsExactlyAsync<NotSupportedException>(() => client.CheckUpdate());
        await Assert.ThrowsExactlyAsync<NotSupportedException>(() => client.GetLatestRelease(false));
        await Assert.ThrowsExactlyAsync<NotSupportedException>(() => client.GetLatestRelease(true));
        await Assert.ThrowsExactlyAsync<NotSupportedException>(() => client.StartUpdate());
        await Assert.ThrowsExactlyAsync<NotSupportedException>(() => client.SwitchReleaseChannel(true, CancellationToken.None));
    }

    [TestMethod]
    public async Task RpcStatusReturnsNoReleaseMetadata()
    {
        var response = await new AppUpdateServer().GetUpdateStatus(new Empty(), null!);
        Assert.AreEqual((UpdateStatus)(int)AppUpdateStatus.notchecked, response.Status);
        Assert.AreEqual(string.Empty, response.Url);
        Assert.AreEqual(string.Empty, response.FileName);
        Assert.AreEqual(string.Empty, response.Version);
        Assert.AreEqual(string.Empty, response.Changelog);
        Assert.AreEqual(DateTime.MinValue, response.Time.ToDateTime());
    }

    [TestMethod]
    public async Task RpcActionsRejectWithUnimplemented()
    {
        var server = new AppUpdateServer();
        var actions = new Func<Task>[]
        {
            () => server.CheckUpdate(new Empty(), null!),
            () => server.GetLatestRelease(new GetLatestReleaseRequest { Channel = ReleaseChannel.Stable }, null!),
            () => server.GetLatestRelease(new GetLatestReleaseRequest { Channel = ReleaseChannel.Beta }, null!),
            () => server.StartUpdate(new Empty(), null!),
            () => server.SwitchReleaseChannel(new SwitchReleaseChannelRequest { Channel = ReleaseChannel.Stable }, null!),
            () => server.SwitchReleaseChannel(new SwitchReleaseChannelRequest { Channel = ReleaseChannel.Beta }, null!)
        };
        foreach (var action in actions)
        {
            var error = await Assert.ThrowsExactlyAsync<RpcException>(action);
            Assert.AreEqual(StatusCode.Unimplemented, error.StatusCode);
        }
    }

    [TestMethod]
    public async Task RpcSubscriptionCompletesWithoutEventsOrBackgroundWork()
    {
        await new AppUpdateServer().SubscribeUpdateChecked(new Empty(), null!, null!);
    }
}
