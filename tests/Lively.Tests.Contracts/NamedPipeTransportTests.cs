using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using GrpcDotNetNamedPipes;
using Lively.Grpc.Client;
using Lively.Grpc.Common.Proto.Desktop;
using Lively.Grpc.Common.Proto.Display;
using Lively.RPC;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Security.Principal;
using System.Diagnostics;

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

    private const string ChildPipeVariable = "LIVELY_CONTRACT_ABRUPT_PIPE";
    private const string ChildParentVariable = "LIVELY_CONTRACT_ABRUPT_PARENT";

    private static NamedPipeChannel CreateSyntheticChannel(string pipe, int connectionTimeout)
    {
        Assert.IsTrue(pipe.StartsWith("lively-contract-", StringComparison.Ordinal));
        return new NamedPipeChannel(".", pipe, new NamedPipeChannelOptions
        {
            ImpersonationLevel = TokenImpersonationLevel.Identification,
            ConnectionTimeout = connectionTimeout
        });
    }

    [TestMethod]
    public async Task ActualPipeMissingEndpointFailsAndSameClientRecovers()
    {
        Assert.IsTrue(OperatingSystem.IsWindows());
        var pipe = "lively-contract-" + Guid.NewGuid().ToString("N");
        var client = new DesktopService.DesktopServiceClient(CreateSyntheticChannel(pipe, 1000));
        var error = await Assert.ThrowsExactlyAsync<RpcException>(() => BoundedUnaryCall.RunAsync(
            token => client.GetCoreStatsAsync(new Empty(), cancellationToken: token), Guard));
        Assert.AreEqual(StatusCode.Unavailable, error.StatusCode);
        using var replacement = new PipeFixture(pipe);
        var response = await BoundedUnaryCall.RunAsync(
            token => client.GetCoreStatsAsync(new Empty(), cancellationToken: token), Guard);
        Assert.AreEqual("synthetic-library", response.BaseDirectory);
        Assert.IsTrue(response.IsCoreInitialized);
        await replacement.Lifetime.Stop().WaitAsync(Guard);
    }

    // The same filtered test executable acts as an isolated synthetic server in
    // the child. It cannot return a passing test result on its own; the parent
    // must prove wire identity, admission, process exit and recovery.
    private static async Task RunAbruptLossChildAsync(string pipe)
    {
        Assert.IsTrue(pipe.StartsWith("lively-contract-", StringComparison.Ordinal));
        Assert.IsTrue(int.TryParse(Environment.GetEnvironmentVariable(ChildParentVariable), out int parentId));
        Assert.AreNotEqual(Environment.ProcessId, parentId);
        using var parent = Process.GetProcessById(parentId);
        Assert.IsFalse(parent.HasExited);
        using var fixture = new PipeFixture(pipe);
        int admitted = 0;
        fixture.Desktop.Stats = _ => Task.FromResult(new GetCoreStatsResponse
        {
            BaseDirectory = pipe,
            AssemblyVersion = Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            IsCoreInitialized = Volatile.Read(ref admitted) != 0
        });
        fixture.Desktop.Create = async (request, context) =>
        {
            if (request.FilePath != pipe)
                throw new RpcException(new Status(StatusCode.InvalidArgument, "Wrong synthetic marker."));
            Interlocked.Increment(ref admitted);
            await Task.Delay(Timeout.InfiniteTimeSpan, context.CancellationToken);
            return new CreateWallpaperResponse();
        };
        // No indefinite child if the parent fails to reach its termination step.
        using var guard = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try { await parent.WaitForExitAsync(guard.Token); }
        catch (OperationCanceledException) when (guard.IsCancellationRequested) { }
        Assert.Fail("Synthetic server was not terminated by its owning test.");
    }

    [TestMethod]
    public async Task ActualPipeAbruptOwnedServerExitFailsAdmittedCallAndRecovers()
    {
        var childPipe = Environment.GetEnvironmentVariable(ChildPipeVariable);
        if (!string.IsNullOrEmpty(childPipe))
        {
            await RunAbruptLossChildAsync(childPipe);
            return;
        }

        Assert.IsTrue(OperatingSystem.IsWindows());
        var pipe = "lively-contract-" + Guid.NewGuid().ToString("N");
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException("Missing test executable path.");
        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        if (string.Equals(Path.GetFileNameWithoutExtension(executable), "dotnet", StringComparison.OrdinalIgnoreCase))
            info.ArgumentList.Add(typeof(NamedPipeTransportTests).Assembly.Location);
        info.ArgumentList.Add("--filter");
        info.ArgumentList.Add("FullyQualifiedName=" + typeof(NamedPipeTransportTests).FullName + "." +
            nameof(ActualPipeAbruptOwnedServerExitFailsAdmittedCallAndRecovers));
        info.Environment[ChildPipeVariable] = pipe;
        info.Environment[ChildParentVariable] = Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture);

        using var child = Process.Start(info) ?? throw new InvalidOperationException("Synthetic server process did not start.");
        var stdout = child.StandardOutput.ReadToEndAsync();
        var stderr = child.StandardError.ReadToEndAsync();
        try
        {
            var client = new DesktopService.DesktopServiceClient(CreateSyntheticChannel(pipe, 15000));
            var identity = await BoundedUnaryCall.RunAsync(
                token => client.GetCoreStatsAsync(new Empty(), cancellationToken: token), Guard);
            Assert.AreEqual(pipe, identity.BaseDirectory);
            Assert.AreEqual(child.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), identity.AssemblyVersion);
            Assert.IsFalse(identity.IsCoreInitialized);

            using var cancellation = new CancellationTokenSource();
            using var pending = client.CreateWallpaperAsync(new CreateWallpaperRequest { FilePath = pipe },
                cancellationToken: cancellation.Token);
            try
            {
                using var admissionGuard = new CancellationTokenSource(Guard);
                while (true)
                {
                    admissionGuard.Token.ThrowIfCancellationRequested();
                    var stats = await BoundedUnaryCall.RunAsync(
                        token => client.GetCoreStatsAsync(new Empty(), cancellationToken: token), TimeSpan.FromSeconds(3));
                    Assert.AreEqual(identity.AssemblyVersion, stats.AssemblyVersion);
                    if (stats.IsCoreInitialized)
                        break;
                    await Task.Delay(100, admissionGuard.Token);
                }
                Assert.IsFalse(pending.ResponseAsync.IsCompleted);
                // Never terminate by name; only the child returned by Process.Start.
                child.Kill();
                await child.WaitForExitAsync().WaitAsync(Guard);
                var error = await Assert.ThrowsExactlyAsync<RpcException>(() => pending.ResponseAsync.WaitAsync(Guard));
                Assert.AreEqual(StatusCode.Unavailable, error.StatusCode);
            }
            finally { cancellation.Cancel(); }

            using var replacement = new PipeFixture(pipe);
            var recovered = await BoundedUnaryCall.RunAsync(
                token => client.GetCoreStatsAsync(new Empty(), cancellationToken: token), Guard);
            Assert.AreEqual("synthetic-library", recovered.BaseDirectory);
            Assert.AreEqual("1.2.3", recovered.AssemblyVersion);
            Assert.IsTrue(recovered.IsCoreInitialized);
            await replacement.Lifetime.Stop().WaitAsync(Guard);
        }
        finally
        {
            if (!child.HasExited)
                child.Kill();
            await child.WaitForExitAsync().WaitAsync(Guard);
            await Task.WhenAll(stdout, stderr).WaitAsync(Guard);
        }
    }
}
