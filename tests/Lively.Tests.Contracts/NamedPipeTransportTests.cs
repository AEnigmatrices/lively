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

        internal Func<CreateWallpaperRequest, ServerCallContext, Task<CreateWallpaperResponse>> Create =
            (_, _) => Task.FromResult(new CreateWallpaperResponse { IsSuccess = true, LivelyInfoPath = "synthetic-entry" });

        public override Task<CreateWallpaperResponse> CreateWallpaper(CreateWallpaperRequest request, ServerCallContext context) =>
            Create(request, context);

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
        private int disposed;
        internal readonly string Pipe;
        internal readonly RpcServerLifetime Lifetime = new();
        internal readonly Desktop Desktop = new();
        internal readonly Displays Displays;
        internal readonly DesktopService.DesktopServiceClient Client;
        internal readonly DisplayService.DisplayServiceClient DisplayClient;

        internal PipeFixture(string? pipe = null)
        {
            Assert.IsTrue(OperatingSystem.IsWindows(), "Windows named-pipe contract requires Windows.");
            Pipe = pipe ?? "lively-contract-" + Guid.NewGuid().ToString("N");
            if (!Pipe.StartsWith("lively-contract-", StringComparison.Ordinal))
                throw new ArgumentException("Only synthetic contract endpoints are allowed.", nameof(pipe));
            server = new NamedPipeServer(Pipe, new NamedPipeServerOptions { CurrentUserOnly = true });
            Displays = new Displays(Lifetime);
            try
            {
                var binder = new RpcAdmissionBinder(server.ServiceBinder, Lifetime);
                DesktopService.BindService(binder, Desktop);
                DisplayService.BindService(binder, Displays);
                server.Start();
                var channel = new NamedPipeChannel(".", Pipe, new NamedPipeChannelOptions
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
            if (Interlocked.Exchange(ref disposed, 1) != 0)
                return;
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

    [TestMethod]
    public async Task ActualPipeSubscriptionReconnectsToReplacementServer()
    {
        using var first = new PipeFixture();
        using var cancellation = new CancellationTokenSource();
        var firstMessage = Signal();
        var retryBoundary = Signal();
        var replacementReady = Signal();
        var secondMessage = Signal();
        int attempts = 0, active = 0, messages = 0;
        var failures = new System.Collections.Concurrent.ConcurrentQueue<Exception>();
        var loop = SubscriptionLoop.RunAsync(async token =>
        {
            Interlocked.Increment(ref attempts);
            if (Interlocked.Increment(ref active) != 1)
                failures.Enqueue(new InvalidOperationException("Overlapping subscription attempts."));
            try
            {
                await SubscriptionStream.ReadAsync(
                    callToken => first.DisplayClient.SubscribeDisplayChanged(new Empty(), cancellationToken: callToken),
                    _ => Task.CompletedTask,
                    (_, _) =>
                    {
                        int count = Interlocked.Increment(ref messages);
                        if (count == 1)
                            firstMessage.TrySetResult();
                        else if (count == 2)
                            secondMessage.TrySetResult();
                        return Task.CompletedTask;
                    }, token);
            }
            finally { Interlocked.Decrement(ref active); }
        }, async token =>
        {
            retryBoundary.TrySetResult();
            await replacementReady.Task.WaitAsync(token);
            // Avoid a hot loop if old listener teardown races replacement.
            await Task.Delay(TimeSpan.FromMilliseconds(100), token);
        }, failures.Enqueue, cancellation.Token);

        PipeFixture? replacement = null;
        try
        {
            await firstMessage.Task.WaitAsync(Guard);
            await first.Lifetime.Stop().WaitAsync(Guard);
            await first.Displays.Detached.Task.WaitAsync(Guard);
            await retryBoundary.Task.WaitAsync(Guard);
            first.Dispose();
            replacement = new PipeFixture(first.Pipe);
            replacement.Desktop.Stats = _ => Task.FromResult(new GetCoreStatsResponse
            {
                BaseDirectory = "replacement-library", AssemblyVersion = "2.0.0", IsCoreInitialized = true
            });
            replacementReady.TrySetResult();
            await secondMessage.Task.WaitAsync(Guard);
            var snapshot = await BoundedUnaryCall.RunAsync(
                token => first.Client.GetCoreStatsAsync(new Empty(), cancellationToken: token), Guard);
            Assert.AreEqual("replacement-library", snapshot.BaseDirectory);
            Assert.AreEqual("2.0.0", snapshot.AssemblyVersion);
            Assert.IsTrue(Volatile.Read(ref attempts) >= 2);
            Assert.AreEqual(2, Volatile.Read(ref messages));
            Assert.IsFalse(failures.Any(e => e is InvalidOperationException && e.Message == "Overlapping subscription attempts."));
            cancellation.Cancel();
            await loop.WaitAsync(Guard);
            await replacement.Displays.Detached.Task.WaitAsync(Guard);
            await replacement.Lifetime.Stop().WaitAsync(Guard);
            Assert.AreEqual(0, Volatile.Read(ref active));
        }
        finally
        {
            cancellation.Cancel();
            replacementReady.TrySetResult();
            try { await loop.WaitAsync(Guard); }
            finally { replacement?.Dispose(); }
        }
    }

    [TestMethod]
    public async Task ActualPipeClientCancellationDetachesIdleSubscription()
    {
        using var fixture = new PipeFixture();
        using var cancellation = new CancellationTokenSource();
        var initial = Signal();
        var read = SubscriptionStream.ReadAsync(
            token => fixture.DisplayClient.SubscribeDisplayChanged(new Empty(), cancellationToken: token),
            _ => Task.CompletedTask,
            (_, _) => { initial.TrySetResult(); return Task.CompletedTask; }, cancellation.Token);
        try
        {
            await initial.Task.WaitAsync(Guard);
            cancellation.Cancel();
            try { await read.WaitAsync(Guard); }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (RpcException error) when (error.StatusCode == StatusCode.Cancelled) { }
            // No server-wide Stop before this assertion: cancellation must cross the pipe.
            await fixture.Displays.Detached.Task.WaitAsync(Guard);
            var stats = await BoundedUnaryCall.RunAsync(
                token => fixture.Client.GetCoreStatsAsync(new Empty(), cancellationToken: token), Guard);
            Assert.IsTrue(stats.IsCoreInitialized);
            await fixture.Lifetime.Stop().WaitAsync(Guard);
        }
        finally { cancellation.Cancel(); }
    }

    [TestMethod]
    public async Task ActualPipeInteractiveClientStopCancelsAdmittedCreate()
    {
        using var fixture = new PipeFixture();
        var entered = Signal();
        var cancelled = Signal();
        var release = Signal();
        int calls = 0;
        fixture.Desktop.Create = async (request, context) =>
        {
            Interlocked.Increment(ref calls);
            if (request.FilePath != "synthetic-input")
                throw new RpcException(new Status(StatusCode.InvalidArgument, "Unexpected synthetic input."));
            entered.TrySetResult();
            try
            {
                await release.Task.WaitAsync(context.CancellationToken);
                return new CreateWallpaperResponse { IsSuccess = true };
            }
            catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
            {
                cancelled.TrySetResult();
                throw;
            }
        };
        var reports = new System.Collections.Concurrent.ConcurrentQueue<Exception>();
        var lifetime = new InteractiveCallLifetime(reports.Enqueue);
        var wait = lifetime.RunAsync(token => fixture.Client.CreateWallpaperAsync(
            new CreateWallpaperRequest { FilePath = "synthetic-input" }, cancellationToken: token));
        try
        {
            await entered.Task.WaitAsync(Guard);
            Assert.IsFalse(wait.IsCompleted);
            var stop = lifetime.Stop();
            try { await wait.WaitAsync(Guard); Assert.Fail("Expected client cancellation."); }
            catch (OperationCanceledException) { }
            catch (RpcException error) when (error.StatusCode == StatusCode.Cancelled) { }
            // Observe request cancellation before any server shutdown can cause it.
            await cancelled.Task.WaitAsync(Guard);
            await stop.WaitAsync(Guard);
            await fixture.Lifetime.Stop().WaitAsync(Guard);
            Assert.AreEqual(1, Volatile.Read(ref calls));
            Assert.AreEqual(0, reports.Count);
        }
        finally
        {
            release.TrySetResult();
            await lifetime.Stop().WaitAsync(Guard);
        }
    }
}
