#nullable enable
using Lively.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Grpc.Client
{
    // Membership is stable, but individual DisplayMonitor objects remain mutable.
    internal sealed class DisplaySnapshot
    {
        internal DisplaySnapshot(IEnumerable<DisplayMonitor> monitors, Rectangle bounds)
        {
            Monitors = Array.AsReadOnly(monitors.ToArray());
            Primary = Monitors.FirstOrDefault(x => x.IsPrimary);
            Bounds = bounds;
        }

        internal ReadOnlyCollection<DisplayMonitor> Monitors { get; }
        internal DisplayMonitor? Primary { get; }
        internal Rectangle Bounds { get; }
    }

    // Refresh writers must be serialized by the owner. Readers may run concurrently.
    internal sealed class DisplaySnapshotState
    {
        private DisplaySnapshot current = new DisplaySnapshot(Array.Empty<DisplayMonitor>(), Rectangle.Empty);

        internal DisplaySnapshot Current => Volatile.Read(ref current);

        internal async Task RefreshAsync(Func<Task<List<DisplayMonitor>>> readMonitors,
            Func<Task<Rectangle>> readBounds, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var monitors = await readMonitors().ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            var bounds = await readBounds().ConfigureAwait(false);
            var next = new DisplaySnapshot(monitors, bounds);
            token.ThrowIfCancellationRequested();
            Volatile.Write(ref current, next);
        }
    }
}
