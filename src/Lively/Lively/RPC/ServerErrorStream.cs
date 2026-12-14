using System;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace Lively.RPC
{
    internal sealed class ServerErrorStreamOverflowException : Exception
    {
        internal ServerErrorStreamOverflowException() : base("Pending error notification capacity exceeded.") { }
    }

    // Distinct errors are delivered in admission order. Overflow terminates the stream
    // after draining admitted messages rather than silently dropping errors.
    internal static class ServerErrorStream
    {
        internal static async Task RunAsync(Action<EventHandler<Exception>> subscribe,
            Action<EventHandler<Exception>> unsubscribe, Func<Exception, Task> write,
            int capacity, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var queue = Channel.CreateBounded<Exception>(new BoundedChannelOptions(capacity)
            {
                FullMode = BoundedChannelFullMode.Wait,
                SingleReader = true,
                SingleWriter = false,
                AllowSynchronousContinuations = false,
            });
            int overflowed = 0;

            void OnError(object sender, Exception error)
            {
                if (token.IsCancellationRequested || Volatile.Read(ref overflowed) != 0)
                    return;

                if (!queue.Writer.TryWrite(error))
                {
                    Interlocked.Exchange(ref overflowed, 1);
                    queue.Writer.TryComplete();
                }
            }

            subscribe(OnError);
            try
            {
                while (await queue.Reader.WaitToReadAsync(token).ConfigureAwait(false))
                {
                    token.ThrowIfCancellationRequested();
                    if (queue.Reader.TryRead(out var error))
                    {
                        token.ThrowIfCancellationRequested();
                        await write(error).ConfigureAwait(false);
                    }
                }
                token.ThrowIfCancellationRequested();
                if (Volatile.Read(ref overflowed) != 0)
                    throw new ServerErrorStreamOverflowException();
            }
            finally
            {
                queue.Writer.TryComplete();
                unsubscribe(OnError);
            }
        }
    }
}
