using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Lively.Core
{
    // Caller serializes desktop mutations. Prepare an entire arrangement before
    // publishing any member; rollback every created instance on failure.
    internal static class WallpaperAttachmentTransaction
    {
        internal static async Task<IReadOnlyList<TWallpaper>> RunAsync<TTarget, TWallpaper>(
            IEnumerable<TTarget> targets,
            Func<TTarget, TWallpaper> create,
            Func<TWallpaper, Task> prepare,
            Action<IReadOnlyList<TWallpaper>> configure,
            Func<TWallpaper, bool> attached,
            List<TWallpaper> active,
            List<TWallpaper> pendingCleanup,
            Func<TWallpaper, Task> dispose) where TWallpaper : class
        {
            var staged = new List<TWallpaper>();
            try
            {
                foreach (var target in targets)
                {
                    var candidate = create(target) ?? throw new InvalidOperationException("Wallpaper factory returned no instance.");
                    staged.Add(candidate);
                    await prepare(candidate);
                    if (!attached(candidate))
                        throw new InvalidOperationException("Wallpaper attachment is not valid.");
                }

                configure(staged);
                // Earlier instances may exit while later displays initialize.
                foreach (var candidate in staged)
                {
                    if (!attached(candidate))
                        throw new InvalidOperationException("Wallpaper attachment was lost before commit.");
                }

                active.AddRange(staged);
                return staged;
            }
            catch (Exception original)
            {
                var errors = new List<Exception> { original };
                for (int i = staged.Count - 1; i >= 0; i--)
                {
                    try { await dispose(staged[i]); }
                    catch (Exception cleanup)
                    {
                        pendingCleanup.Add(staged[i]);
                        errors.Add(cleanup);
                    }
                }

                if (errors.Count != 1)
                    throw new AggregateException("Wallpaper attachment and rollback failed.", errors);
                throw;
            }
        }

        internal static async Task RetryCleanupAsync<T>(List<T> pending, Func<T, Task> dispose)
        {
            var errors = new List<Exception>();
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                try
                {
                    await dispose(pending[i]);
                    pending.RemoveAt(i);
                }
                catch (Exception error) { errors.Add(error); }
            }
            if (errors.Count > 0)
                throw new AggregateException("Pending wallpaper rollback cleanup failed.", errors);
        }

        internal static void RetryCleanup<T>(List<T> pending, Action<T> dispose)
        {
            var errors = new List<Exception>();
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                try
                {
                    dispose(pending[i]);
                    pending.RemoveAt(i);
                }
                catch (Exception error) { errors.Add(error); }
            }
            if (errors.Count > 0)
                throw new AggregateException("Pending wallpaper rollback cleanup failed.", errors);
        }
    }
}
