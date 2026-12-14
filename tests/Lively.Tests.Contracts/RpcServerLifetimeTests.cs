using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Lively.Grpc.Common.Proto.Commands;
using Lively.Grpc.Common.Proto.Desktop;
using Lively.Grpc.Common.Proto.Display;
using Lively.Grpc.Common.Proto.Settings;
using Lively.Grpc.Common.Proto.Update;
using Lively.RPC;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class RpcServerLifetimeTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);
    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private sealed class CaptureBinder : ServiceBinderBase
    {
        internal readonly Dictionary<string, Delegate> Methods = new();
        internal int UnaryCount, StreamingCount;
        public override void AddMethod<TRequest, TResponse>(Method<TRequest, TResponse> method,
            UnaryServerMethod<TRequest, TResponse>? handler)
        {
            Methods.Add(method.FullName, handler!);
            UnaryCount++;
        }

        public override void AddMethod<TRequest, TResponse>(Method<TRequest, TResponse> method,
            ServerStreamingServerMethod<TRequest, TResponse>? handler)
        {
            Methods.Add(method.FullName, handler!);
            StreamingCount++;
        }

        internal T Find<T>(string name) where T : Delegate =>
            (T)Methods.Single(x => x.Key.EndsWith("/" + name, StringComparison.Ordinal)).Value;
    }

    private sealed class Commands : CommandsService.CommandsServiceBase
    {
        internal Func<Task<Empty>> Invoke = () => Task.FromResult(new Empty());
        public override Task<Empty> ShowUI(Empty request, ServerCallContext context) => Invoke();
    }

    private sealed class Displays : DisplayService.DisplayServiceBase
    {
        internal Func<Task> Invoke = () => Task.CompletedTask;
        public override Task SubscribeDisplayChanged(Empty request, IServerStreamWriter<Empty> writer, ServerCallContext context) => Invoke();
    }

    private sealed class Desktop : DesktopService.DesktopServiceBase { }
    private sealed class Settings : SettingsService.SettingsServiceBase { }
    private sealed class Updates : UpdateService.UpdateServiceBase { }

    [TestMethod]
    public void AllGeneratedMethodsBindThroughAdmissionWrapper()
    {
        var inner = new CaptureBinder();
        var binder = new RpcAdmissionBinder(inner, new RpcServerLifetime());
        CommandsService.BindService(binder, new Commands());
        DisplayService.BindService(binder, new Displays());
        DesktopService.BindService(binder, new Desktop());
        SettingsService.BindService(binder, new Settings());
        UpdateService.BindService(binder, new Updates());
        Assert.AreEqual(37, inner.Methods.Count);
        Assert.AreEqual(31, inner.UnaryCount);
        Assert.AreEqual(6, inner.StreamingCount);
    }

    [TestMethod]
    public async Task UnaryAdmissionClosesAndDrainsAdmittedHandler()
    {
        var lifetime = new RpcServerLifetime();
        var inner = new CaptureBinder();
        var release = new TaskCompletionSource<Empty>(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        CommandsService.BindService(new RpcAdmissionBinder(inner, lifetime), new Commands
        {
            Invoke = () => { calls++; return release.Task; }
        });
        var handler = inner.Find<UnaryServerMethod<Empty, Empty>>("ShowUI");
        var admitted = handler(new Empty(), null!);
        try
        {
            var stop = lifetime.Stop();
            Assert.AreSame(stop, lifetime.Stop());
            Assert.IsFalse(stop.IsCompleted);
            var error = await Assert.ThrowsExactlyAsync<RpcException>(() => handler(new Empty(), null!));
            Assert.AreEqual(StatusCode.Unavailable, error.StatusCode);
            Assert.AreEqual(1, calls);
            var expected = new Empty();
            release.TrySetResult(expected);
            Assert.AreSame(expected, await admitted.WaitAsync(Guard));
            await stop.WaitAsync(Guard);
        }
        finally { release.TrySetResult(new Empty()); await lifetime.Stop().WaitAsync(Guard); }
    }

    [TestMethod]
    public async Task StreamingAdmissionClosesAndDrainsAdmittedHandler()
    {
        var lifetime = new RpcServerLifetime();
        var inner = new CaptureBinder();
        var release = Signal();
        DisplayService.BindService(new RpcAdmissionBinder(inner, lifetime), new Displays { Invoke = () => release.Task });
        var handler = inner.Find<ServerStreamingServerMethod<Empty, Empty>>("SubscribeDisplayChanged");
        var admitted = handler(new Empty(), null!, null!);
        try
        {
            var stop = lifetime.Stop();
            Assert.IsFalse(stop.IsCompleted);
            var error = await Assert.ThrowsExactlyAsync<RpcException>(() => handler(new Empty(), null!, null!));
            Assert.AreEqual(StatusCode.Unavailable, error.StatusCode);
            release.TrySetResult();
            await admitted.WaitAsync(Guard);
            await stop.WaitAsync(Guard);
        }
        finally { release.TrySetResult(); await lifetime.Stop().WaitAsync(Guard); }
    }

    [TestMethod]
    public async Task FaultedHandlerReleasesLease()
    {
        var lifetime = new RpcServerLifetime();
        var inner = new CaptureBinder();
        var failure = new InvalidOperationException("Synthetic handler fault.");
        CommandsService.BindService(new RpcAdmissionBinder(inner, lifetime), new Commands
        {
            Invoke = () => throw failure
        });
        var handler = inner.Find<UnaryServerMethod<Empty, Empty>>("ShowUI");
        var actual = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => handler(new Empty(), null!));
        Assert.AreSame(failure, actual);
        await lifetime.Stop().WaitAsync(Guard);
    }

    [TestMethod]
    public async Task LinkedTokensRespectRequestAndServerCancellation()
    {
        var lifetime = new RpcServerLifetime();
        using var request = new CancellationTokenSource();
        using var first = lifetime.LinkCancellation(request.Token);
        using var second = lifetime.LinkCancellation(CancellationToken.None);
        request.Cancel();
        Assert.IsTrue(first.IsCancellationRequested);
        Assert.IsFalse(second.IsCancellationRequested);
        await lifetime.Stop().WaitAsync(Guard);
        Assert.IsTrue(second.IsCancellationRequested);
        using var late = lifetime.LinkCancellation(CancellationToken.None);
        Assert.IsTrue(late.IsCancellationRequested);
    }

    [TestMethod]
    public async Task DesktopDrainBeginsOnlyAfterAdmittedHandlersRelease()
    {
        var lifetime = new RpcServerLifetime();
        using var lease = lifetime.Enter();
        int calls = 0;
        var drain = lifetime.DrainThenAsync(_ =>
        {
            calls++;
            return Task.FromResult(true);
        }, CancellationToken.None);
        Assert.IsFalse(drain.IsCompleted);
        Assert.AreEqual(0, calls);
        lease.Dispose();
        Assert.IsTrue(await drain.WaitAsync(Guard));
        lease.Dispose();
        Assert.AreEqual(1, calls);
    }

    [TestMethod]
    public async Task CancelledDrainDoesNotStartDesktopCleanup()
    {
        var lifetime = new RpcServerLifetime();
        using var lease = lifetime.Enter();
        using var cancellation = new CancellationTokenSource();
        int calls = 0;
        var drain = lifetime.DrainThenAsync(_ =>
        {
            calls++;
            return Task.FromResult(true);
        }, cancellation.Token);
        cancellation.Cancel();
        try { await drain.WaitAsync(Guard); Assert.Fail("Expected cancellation."); }
        catch (OperationCanceledException) { }
        lease.Dispose();
        await lifetime.Stop().WaitAsync(Guard);
        Assert.AreEqual(0, calls);
    }
}
