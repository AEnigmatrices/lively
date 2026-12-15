using System;
using System.Collections.Generic;
using System.Linq;
using Lively.Models;

namespace Lively.Common.Helpers.Storage
{
    // Saved layout values are not live display-manager objects. Capture
    // detached entries and monitors before persistence and on every read.
    public sealed class WallpaperLayoutStore
    {
        private readonly object gate = new object();
        private readonly ProtectedJsonStorage<List<WallpaperLayoutModel>> storage;
        private List<WallpaperLayoutModel> current;

        public WallpaperLayoutStore(string path) => storage = new(path);

        public string Reload()
        {
            lock (gate)
            {
                var loaded = storage.LoadOrCreate(() => new List<WallpaperLayoutModel>());
                current = Clone(loaded);
                return storage.LastRecoveryMessage;
            }
        }

        public List<WallpaperLayoutModel> GetSnapshot()
        {
            lock (gate)
                return Clone(RequireCurrent());
        }

        public void Replace(IEnumerable<WallpaperLayoutModel> layout)
        {
            lock (gate)
            {
                RequireCurrent();
                var candidate = Clone(layout);
                storage.Save(candidate);
                current = candidate;
            }
        }

        public void SaveCurrent()
        {
            lock (gate)
                storage.Save(RequireCurrent());
        }

        private List<WallpaperLayoutModel> RequireCurrent() =>
            current ?? throw new InvalidOperationException("Wallpaper layout has not loaded.");

        // Preserve legacy null entries/displays for the existing restore
        // policy to handle. Preserve order and every serialized monitor value.
        private static List<WallpaperLayoutModel> Clone(IEnumerable<WallpaperLayoutModel> layout) =>
            layout.Select(entry => entry == null ? null :
                new WallpaperLayoutModel(CloneMonitor(entry.Display), entry.LivelyInfoPath)).ToList();

        private static DisplayMonitor CloneMonitor(DisplayMonitor display) =>
            display == null ? null : new DisplayMonitor
            {
                DeviceId = display.DeviceId,
                DeviceName = display.DeviceName,
                DisplayName = display.DisplayName,
                HMonitor = display.HMonitor,
                Index = display.Index,
                IsPrimary = display.IsPrimary,
                Bounds = display.Bounds,
                WorkingArea = display.WorkingArea,
                isStale = display.isStale
            };
    }
}
