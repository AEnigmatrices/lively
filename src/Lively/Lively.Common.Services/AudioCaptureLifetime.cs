#nullable enable
using System;
using System.Collections.Generic;

namespace Lively.Common.Services
{
    // Stop requests native retirement; only RecordingStopped confirms it.
    // Serialize control operations and release each generation exactly once.
    internal sealed class AudioCaptureLifetime<T> where T : class
    {
        private readonly object gate = new();
        private readonly HashSet<T> owned = new(ReferenceEqualityComparer.Instance);
        private readonly Func<string?, T> create;
        private readonly Action<T> start, stop, release;
        private T? current;
        private string? deviceId;
        private bool requested, sealedAdmission;

        internal AudioCaptureLifetime(Func<string?, T> create, Action<T> start,
            Action<T> stop, Action<T> release)
        {
            this.create = create;
            this.start = start;
            this.stop = stop;
            this.release = release;
        }

        internal void Start(string? id) => StartOrRestart(id, false);
        internal void Restart() => StartOrRestart(null, true);

        private void StartOrRestart(string? id, bool notification)
        {
            T? failed = null;
            try
            {
                lock (gate)
                {
                    if (sealedAdmission || (notification && !requested))
                        return;
                    if (!notification)
                    {
                        if (requested && current != null &&
                            string.Equals(deviceId, id, StringComparison.Ordinal))
                            return;
                        requested = true;
                        deviceId = id;
                    }
                    StopCurrent();
                    var next = create(deviceId);
                    owned.Add(next);
                    current = next;
                    try { start(next); }
                    catch
                    {
                        if (ReferenceEquals(current, next))
                            current = null;
                        if (owned.Remove(next))
                            failed = next;
                        throw;
                    }
                }
            }
            finally
            {
                if (failed != null)
                    release(failed);
            }
        }

        // Called under gate; never wait for RecordingStopped.
        private void StopCurrent()
        {
            var previous = current;
            current = null;
            if (previous != null)
                stop(previous);
        }

        internal void Stop()
        {
            lock (gate)
            {
                requested = false;
                StopCurrent();
            }
        }

        internal void Seal()
        {
            lock (gate)
            {
                sealedAdmission = true;
                requested = false;
                StopCurrent();
            }
        }

        internal bool IsCurrent(T capture)
        {
            lock (gate)
                return !sealedAdmission && requested && ReferenceEquals(current, capture);
        }

        internal void RecordingStopped(T capture)
        {
            lock (gate)
            {
                if (!owned.Remove(capture))
                    return;
                if (ReferenceEquals(current, capture))
                    current = null;
            }
            release(capture);
        }
    }
}
