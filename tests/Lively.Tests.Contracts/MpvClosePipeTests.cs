using System.IO.Pipes;
using Lively.Common.Helpers.IPC;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class MpvClosePipeTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    [TestMethod]
    public async Task BoundedPipeDeliveryPreservesQuitJsonAndNewline()
    {
        var name = "lively-contract-" + Guid.NewGuid().ToString("N");
        using var server = new NamedPipeServerStream(name, PipeDirection.In, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        using var guard = new CancellationTokenSource(Guard);
        var receive = Task.Run(async () =>
        {
            await server.WaitForConnectionAsync(guard.Token);
            using var reader = new StreamReader(server);
            return await reader.ReadToEndAsync(guard.Token);
        });
        const string quit = "{\"command\":[\"quit\"]}\n";
        await PipeClient.SendMessageAsync(name, quit, 3000).WaitAsync(Guard);
        Assert.AreEqual(quit, await receive.WaitAsync(Guard));
    }

    [TestMethod]
    public async Task MissingPipeFailsWithinFiniteBudget()
    {
        var name = "lively-contract-" + Guid.NewGuid().ToString("N");
        try
        {
            await PipeClient.SendMessageAsync(name, "quit\n", 100).WaitAsync(Guard);
            Assert.Fail("Expected a bounded connection failure.");
        }
        catch (OperationCanceledException)
        {
            // The shared connection/write deadline can win.
        }
        catch (TimeoutException)
        {
            // The connect timeout can win instead; distinguish the outer guard below.
        }
        // Use a separate task to verify a completion before the outer test guard.
        var attempt = PipeClient.SendMessageAsync(name, "quit\n", 100);
        var completed = await Task.WhenAny(attempt, Task.Delay(Guard));
        Assert.AreSame(attempt, completed);
        Assert.IsTrue(attempt.IsFaulted || attempt.IsCanceled);
        _ = attempt.Exception;
    }

    [TestMethod]
    public async Task InfinitePipeBudgetIsRejected()
    {
        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() =>
            PipeClient.SendMessageAsync("unused", "quit", -1));
    }
}
