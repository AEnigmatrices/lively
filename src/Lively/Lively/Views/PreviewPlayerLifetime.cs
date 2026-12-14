#nullable enable
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Lively.Views
{
    // All admission and resource changes belong to the owning dispatcher.
    internal sealed class PreviewPlayerLifetime<T> where T : class
    {
        private Task? load;
        private bool cleanupStarted, cleaning, disposed;
        internal T? Player { get; private set; }
        internal bool CleanupStarted => cleanupStarted;
        internal bool LoadSucceeded => load?.IsCompletedSuccessfully == true;

        internal Task LoadAsync(Func<Task> initialize)
        {
            if (cleanupStarted)
                return Task.FromException(new InvalidOperationException("Preview cleanup has started."));
            if (load != null)
                return load;

            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            load = completion.Task; // Publish before invoking potentially reentrant code.
            _ = RunLoadAsync(initialize, completion);
            return load;
        }

        private static async Task RunLoadAsync(Func<Task> initialize, TaskCompletionSource completion)
        {
            try { await initialize(); completion.TrySetResult(); }
            catch (Exception error) { completion.TrySetException(error); }
        }

        internal void Own(T player)
        {
            ArgumentNullException.ThrowIfNull(player);
            if (cleanupStarted || Player != null || load == null || load.IsCompleted)
                throw new InvalidOperationException("No available preview player admission.");
            Player = player;
        }

        // Dispose is the terminal release contract. Once attempted, never invoke
        // earlier native operations on a potentially partially disposed player.
        internal bool TryCleanup(Action<T> detach, Action<T> close, Action<T> dispose,
            out IReadOnlyList<Exception> errors)
        {
            var failures = new List<Exception>();
            errors = failures;
            if (cleaning || (load != null && !load.IsCompleted))
                return false;
            if (disposed)
                return true;

            var firstAttempt = !cleanupStarted;
            cleanupStarted = true;
            cleaning = true;
            try
            {
                var player = Player;
                if (player != null)
                {
                    if (firstAttempt)
                    {
                        try { detach(player); }
                        catch (Exception error) { failures.Add(error); }
                        try { close(player); }
                        catch (Exception error) { failures.Add(error); }
                    }
                    try { dispose(player); }
                    catch (Exception error) { failures.Add(error); return false; }
                }
                Player = null;
                disposed = true;
                return true;
            }
            finally { cleaning = false; }
        }
    }
}
