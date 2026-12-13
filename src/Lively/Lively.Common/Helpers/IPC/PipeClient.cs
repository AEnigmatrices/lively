using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Common.Helpers.IPC
{
    public class PipeClient
    {
        public static void SendMessage(string channelName, string msg)
        {
            using var pipeClient = new NamedPipeClientStream(".", channelName, PipeDirection.Out);
            pipeClient.Connect(0);
            var writer = new StreamWriter(pipeClient) { AutoFlush = true };
            writer.Write(msg);
            writer.Flush();
            writer.Close();
            pipeClient.Dispose();
        }

        // One finite budget for connection and write; the existing synchronous
        // message API remains unchanged for ordinary commands.
        public static async Task SendMessageAsync(string channelName, string msg, int timeoutMilliseconds)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(timeoutMilliseconds);
            using var deadline = new CancellationTokenSource(timeoutMilliseconds);
            using var pipe = new NamedPipeClientStream(".", channelName, PipeDirection.Out, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(timeoutMilliseconds, deadline.Token).ConfigureAwait(false);
            await pipe.WriteAsync(Encoding.UTF8.GetBytes(msg).AsMemory(), deadline.Token).ConfigureAwait(false);
            await pipe.FlushAsync(deadline.Token).ConfigureAwait(false);
        }
    }
}
