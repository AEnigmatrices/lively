using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using GrpcDotNetNamedPipes;
using Lively.Grpc.Client;
using Lively.Grpc.Common.Proto.Desktop;
using Lively.Grpc.Common.Proto.Display;
using Lively.RPC;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Security.Principal;

namespace Lively.Tests.Contracts;

// Real local transport; never bind the production endpoint or start Core.
[TestClass]
public sealed class NamedPipeTransportTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(20);
    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private sealed class Desktop : DesktopService.DesktopServiceBase
    {
        internal Func<ServerCallContext, Task<GetCoreStatsResponse>> Stats =
            _ => Task.FromResult(new GetCoreStatsResponse
            {
                BaseDirectory = "synthetic-library", AssemblyVersion = "1.2.3", IsCoreInitialized = true
            });

        public override Task<GetCoreStatsResponse> GetCoreStats(Empty request, ServerCallContext context) => Stats(context);

        public override async Task GetWallpapers(Empty request, IServerStreamWriter<GetWallpapersResponse> writer, ServerCallContext context)
        {
            foreach (var name in new[] { "first", "second", "third" })
                await writer.WriteAsync(new GetWallpapersResponse { LivelyInfoPath = name });
        }
    }

    private sealed class Displays : DisplayService.DisplayServiceBase
    {
        private readonly RpcServerLifetime lifetime;
        private event EventHandler? Changed;
        internal readonly TaskCompletionSource Detached = Signal();

        internal Displays(RpcServerLifetime lifetime) => this.lifetime = lifetime;

        public override async Task SubscribeDisplayChanged(Empty request, IServerStreamWriter<Empty> writer, ServerCallContext context)
        {
            using var linked = lifetime.LinkCancellation(context.CancellationToken);
            try
            {
                await ServerChangeStream.RunAsync(
                    handler => Changed += handler,
                    handler => { Changed -= handler; Detached.TrySetResult(); },
                    () => writer.WriteAsync(new Empty()), linked.Token);
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested) { }
        }
    }

    private sealed class PipeFixture : IDisposable
    {
        private readonly NamedPipeServer server;
        internal readonly RpcServerLifetime Lifetime = new();
        internal readonly Desktop Desktop = new();
        internal readonly Displays Displays;
        internal readonly DesktopService.DesktopServiceClient Client;
        internal readonly DisplayService.DisplayServiceClient DisplayClient;

        internal PipeFixture()
        {
            Assert.IsTrue(OperatingSystem.IsWindows(), "Windows named-pipe contract requires Windows.");
            var pipe = "lively-contract-" + Guid.NewGuid().ToString("N");
            server = new NamedPipeServer(pipe, new NamedPipeServerOptions { CurrentUserOnly = true });
            Displays = new Displays(Lifetime);
            try
            {
                var binder = new RpcAdmissionBinder(server.ServiceBinder, Lifetime);
                DesktopService.BindService(binder, Desktop);
                DisplayService.BindService(binder, Displays);
                server.Start();
                var channel = new NamedPipeChannel(".", pipe, new NamedPipeChannelOptions
                {
                    ImpersonationLevel = TokenImpersonationLevel.Identification
                });
                Client = new DesktopService.DesktopServiceClient(channel);
                DisplayClient = new DisplayService.DisplayServiceClient(channel);
            }
            catch { server.Dispose(); throw; }
        }

        public void Dispose()
        {
            _ = Lifetime.Stop();
            server.Dispose();
        }
    }

    [TestMethod]
    public async Task ActualPipeUnaryRoundTripPreservesTypedResponse()
    {
        using var fixture = new PipeFixture();
        var response = await BoundedUnaryCall.RunAsync(
            token => fixture.Client.GetCoreStatsAsync(new Empty(), cancellationToken: token), Guard);
        Assert.AreEqual("synthetic-library", response.BaseDirectory);
        Assert.AreEqual("1.2.3", response.AssemblyVersion);
        Assert.IsTrue(response.IsCoreInitialized);
        await fixture.Lifetime.Stop().WaitAsync(Guard);
    }

    [TestMethod]
    public async Task ActualPipePropagatesExplicitStatusAndShutdownRejection()
    {
        using var fixture = new PipeFixture();
        int calls = 0;
        fixture.Desktop.Stats = _ =>
        {
            Interlocked.Increment(ref calls);
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Synthetic rejection."));
        };
        var error = await Assert.ThrowsExactlyAsync<RpcException>(() => BoundedUnaryCall.RunAsync(
            token => fixture.Client.GetCoreStatsAsync(new Empty(), cancellationToken: token), Guard));
        Assert.AreEqual(StatusCode.InvalidArgument, error.StatusCode);
        Assert.AreEqual("Synthetic rejection.", error.Status.Detail);
        await fixture.Lifetime.Stop().WaitAsync(Guard);
        var rejected = await Assert.ThrowsExactlyAsync<RpcException>(() => BoundedUnaryCall.RunAsync(
            token => fixture.Client.GetCoreStatsAsync(new Empty(), cancellationToken: token), Guard));
        Assert.AreEqual(StatusCode.Unavailable, rejected.StatusCode);
        Assert.AreEqual(1, calls);
    }

    [TestMethod]
    public async Task ActualPipeFiniteStreamPreservesOrderedResponses()
    {
        using var fixture = new PipeFixture();
        var responses = await BoundedFiniteStream.ReadAsync(
            token => fixture.Client.GetWallpapers(new Empty(), cancellationToken: token), Guard);
        CollectionAssert.AreEqual(new[] { "first", "second", "third" },
            responses.Select(x => x.LivelyInfoPath).ToArray());
        await fixture.Lifetime.Stop().WaitAsync(Guard);
    }

    [TestMethod]
    public async Task ActualPipeBoundedUnaryTimeoutCancelsServerRequest()
    {
        using var fixture = new PipeFixture();
        var entered = Signal();
        var cancelled = Signal();
        var exited = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = Signal();
        fixture.Desktop.Stats = async context =>
        {
            entered.TrySetResult();
            try
            {
                await release.Task.WaitAsync(context.CancellationToken);
                return new GetCoreStatsResponse();
            }
            catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
            {
                // Observe the handler's cancelled wait directly. A separate token
                // callback can be unregistered during cancellation unwinding.
                cancelled.TrySetResult();
                throw;
            }
            finally
            {
                exited.TrySetResult(context.CancellationToken.IsCancellationRequested);
            }
        };
        var wait = BoundedUnaryCall.RunAsync(
            token => fixture.Client.GetCoreStatsAsync(new Empty(), cancellationToken: token), TimeSpan.FromSeconds(5));
        try
        {
            await entered.Task.WaitAsync(Guard);
            await Assert.ThrowsExactlyAsync<TimeoutException>(() => wait.WaitAsync(Guard));
            try
            {
                await cancelled.Task.WaitAsync(Guard);
            }
            catch (TimeoutException)
            {
                Assert.Fail(exited.Task.IsCompletedSuccessfully
                    ? $"Server handler exited; cancellation token signalled: {exited.Task.Result}."
                    : "Server handler is still awaiting request cancellation.");
            }
            Assert.IsTrue(await exited.Task.WaitAsync(Guard), "Server request token must be cancelled.");
            await fixture.Lifetime.Stop().WaitAsync(Guard);
        }
        finally
        {
            release.TrySetResult();
        }
    }

    [TestMethod]
    public async Task ActualPipeServerStopCancelsIdleChangeStreamAndDrains()
    {
        using var fixture = new PipeFixture();
        using var cancellation = new CancellationTokenSource(Guard);
        using var call = fixture.DisplayClient.SubscribeDisplayChanged(new Empty(), cancellationToken: cancellation.Token);
        Assert.IsTrue(await call.ResponseStream.MoveNext(cancellation.Token).WaitAsync(Guard));
        var stop = fixture.Lifetime.Stop();
        await fixture.Displays.Detached.Task.WaitAsync(Guard);
        Assert.IsFalse(await call.ResponseStream.MoveNext(cancellation.Token).WaitAsync(Guard));
        await stop.WaitAsync(Guard);
    }
}
