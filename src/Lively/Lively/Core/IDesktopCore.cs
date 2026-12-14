using Lively.Models;
using Lively.Models.Enums;
using Lively.Models.Message;
using System;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Core
{
    public interface IDesktopCore : IDisposable
    {
        IntPtr DesktopWorkerW { get; }
        /// <summary>
        /// Stable snapshot of running wallpaper membership. Instances themselves remain mutable.
        /// </summary>
        ReadOnlyCollection<IWallpaper> Wallpapers { get; }
        Task<bool> ShutdownAsync(CancellationToken cancellationToken);
        Task CloseAllWallpapersAsync();
        Task CloseWallpaperAsync(LibraryModel wp);
        Task CloseWallpaperAsync(DisplayMonitor display);
        Task CloseWallpaperAsync(WallpaperType type);
        Task ResetWallpaperAsync();
        Task RestartWallpaper();
        Task RestartWallpaper(DisplayMonitor display);
        void RestoreWallpaper();
        void SendMessageWallpaper(string info_path, IpcMessage msg);
        void SendMessageWallpaper(DisplayMonitor display, string info_path, IpcMessage msg);
        Task SetWallpaperAsync(LibraryModel wallpaper, DisplayMonitor display);

        // Screensaver
        void StartScreensaverIdleTimer(uint idleTime);
        void StopScreensaverIdleTimer();

        /// <summary>
        /// Wallpaper set/removed.
        /// </summary>
        public event EventHandler WallpaperChanged;
        /// <summary>
        /// Error occured in wallpaper core.
        /// </summary>
        public event EventHandler<Exception> WallpaperError;
        /// <summary>
        /// Wallpaper core services restarted.
        /// </summary>
        public event EventHandler WallpaperReset;
    }
}