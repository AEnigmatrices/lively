namespace Lively.Core.Watchdog
{
    // Factory supplies the same singleton to desktop, preview and screensaver players.
    public interface IProcessBackedWallpaper
    {
        IWatchdogService Watchdog { set; }
    }
}
