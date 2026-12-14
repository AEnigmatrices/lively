using System;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace Lively.RPC
{
    // Empty change messages invalidate state, so one pending notification is enough.
    internal static class ServerChangeStream
    {
        internal static async Task RunAsync(Action<EventHandler> subscribe, Action<EventHandler> unsubscribe,
            Func<Task> write, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var queue = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
            {
                FullMode = BoundedChannelFullMode.DropWrite,
                SingleReader = true,
                SingleWriter = false,
                AllowSynchronousContinuations = false,
            });

            void OnChange(object sender, EventArgs args) => queue.Writer.TryWrite(true);

            subscribe(OnChange);
            try
            {
                // Signal only after registration, closing the initial client refresh gap.
                queue.Writer.TryWrite(true);
                while (await queue.Reader.WaitToReadAsync(token).ConfigureAwait(false))
                {
                    token.ThrowIfCancellationRequested();
                    if (queue.Reader.TryRead(out _))
                    {
                        token.ThrowIfCancellationRequested();
                        await write().ConfigureAwait(false);
                    }
                }
            }
            finally
            {
                queue.Writer.TryComplete();
                unsubscribe(OnChange);
            }
        }
    }
}
