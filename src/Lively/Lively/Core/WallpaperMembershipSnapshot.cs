using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;

namespace Lively.Core
{
    // A single serialized writer owns the mutable source list. Readers get a
    // stable, read-only membership snapshot without waiting on desktop IPC or UI.
    // This is not a lifetime lease: individual wallpaper objects remain mutable.
    internal sealed class WallpaperMembershipSnapshot<T>
    {
        private ReadOnlyCollection<T> current = Array.AsReadOnly(Array.Empty<T>());

        internal ReadOnlyCollection<T> Current => Volatile.Read(ref current);

        internal void Publish(IEnumerable<T> source)
        {
            // Never wrap the live list. Complete the copy before publication.
            var next = Array.AsReadOnly(source.ToArray());
            Volatile.Write(ref current, next);
        }
    }
}
