using System.Diagnostics;

namespace Lively.Core.Watchdog
{
    /// <summary>
    /// External service to monitor and close wallpaper plugins in the event of failure.
    /// </summary>
    public interface IWatchdogService
    {
        public bool IsRunning { get; }
        /// <summary>
        /// Add program to monitor.
        /// </summary>
        /// <param name="process">Actual Process object launched by Core.</param>
        void Add(Process process);
        /// <summary>
        /// Clear programs currently being monitored.
        /// </summary>
        void Clear();
        /// <summary>
        /// Remove the given program from being monitored.
        /// </summary>
        /// <param name="process">Previously registered Process object.</param>
        void Remove(Process process);
        /// <summary>
        /// Start watchdog service.
        /// </summary>
        void Start();
    }
}