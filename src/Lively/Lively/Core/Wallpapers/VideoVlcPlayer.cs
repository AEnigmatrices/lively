using Lively.Common;
using Lively.Common.Extensions;
using Lively.Common.Helpers;
using Lively.Models;
using Lively.Models.Enums;
using Lively.Models.Message;
using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using Lively.Core.Watchdog;

namespace Lively.Core.Wallpapers
{
    //Ref: 
    //https://github.com/rocksdanister/lively/discussions/342
    //https://wiki.videolan.org/documentation:modules/rc/
    public class VideoVlcPlayer : IWallpaper, IProcessBackedWallpaper
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
        private readonly WallpaperStartupCancellation startupCancellation = new();
        private readonly Process process;
        private readonly object lifetimeGate = new();
        private readonly WallpaperLaunchGuard launchGuard = new();
        private OwnedProcessShutdown shutdown;
        private Task<OwnedShutdownOutcome> shutdownTask;
        private bool starting;
        private bool exitCleanupClaimed;
        private readonly WallpaperExitGuard exitObservation = new();
        private volatile bool stopRequested;
        private volatile bool isExited;
        public Process OwnedProcess => process;
        public IWatchdogService Watchdog { private get; set; }
        private static int globalCount;
        private readonly int uniqueId;
        private readonly int timeOut;

        public event EventHandler Exited;
        public event EventHandler Loaded;

        public bool IsLoaded => Handle != IntPtr.Zero;

        public WallpaperType Category => Model.LivelyInfo.Type;

        public LibraryModel Model { get; }

        public IntPtr Handle { get; private set; }

        public IntPtr InputHandle => IntPtr.Zero;

        public int? Pid { get; private set; } = null;

        public DisplayMonitor Screen { get; set; }

        public string LivelyPropertyCopyPath => null;

        public bool IsExited => isExited;

        public VideoVlcPlayer(string path, LibraryModel model, DisplayMonitor display, WallpaperScaler scaler = WallpaperScaler.fill, bool hwAccel = true)
        {
            var scalerArg = scaler switch
            {
                WallpaperScaler.none => "--no-autoscale ",
                WallpaperScaler.fill => "--aspect-ratio=" + display.Bounds.Width + ":" + display.Bounds.Height,
                WallpaperScaler.uniform => "--autoscale",
                WallpaperScaler.uniformFill => "--crop=" + display.Bounds.Width + ":" + display.Bounds.Height,
                _ => "--autoscale",
            };


            // Ref: https://wiki.videolan.org/VLC_command-line_help/
            var cmdArgs = new StringBuilder();
            //repeat file
            cmdArgs.Append("--loop ");
            //--no-video-title.
            cmdArgs.Append("--no-osd ");
            //video stretch algorithm.
            cmdArgs.Append(scalerArg + " ");
            //hide menus and controls.
            cmdArgs.Append("--qt-minimal-view ");
            //do not create system-tray icon.
            cmdArgs.Append("--no-qt-system-tray ");
            //prevent player window resizing to video size.
            cmdArgs.Append("--no-qt-video-autoresize ");
            //allow screensaver.
            cmdArgs.Append("--no-disable-screensaver ");
            //open window at (-9999,0), not working without: --no-embedded-video
            cmdArgs.Append("--video-x=-9999 --video-y=0 ");
            //gpu decode preference.
            cmdArgs.Append(hwAccel ? "--avcodec-hw=any " : "--avcodec-hw=none ");
            //media file path.
            cmdArgs.Append("\"" + path + "\"");

            this.process = new Process()
            {
                EnableRaisingEvents = true,
                StartInfo = new ProcessStartInfo
                {
                    FileName = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Constants.PlayerPartialPaths.VlcPath),
                    UseShellExecute = false,
                    WorkingDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Constants.PlayerPartialPaths.VlcDir),
                    Arguments = cmdArgs.ToString(),
                },
            };
            this.Model = model;
            this.Screen = display;
            this.timeOut = 20000;

            //for logging purpose
            uniqueId = globalCount++;
        }

        // Preserve the existing immediate-stop policy for standalone VLC.
        public void Close() => Terminate();

        public void Terminate()
        {
            Task<OwnedShutdownOutcome> pending;
            OwnedProcessShutdown owned;
            lock (lifetimeGate)
            {
                stopRequested = true;
                startupCancellation.Cancel();
                owned = shutdown;
                if (owned == null)
                {
                    // A never-launched Process cannot raise Exited. Release its resources
                    // without dropping an associated live process or its watchdog entry.
                    if (!starting && !exitCleanupClaimed &&
                        WallpaperProcessLifetime.DisposeIfUnstarted(process, () =>
                        {
                            process.Exited -= Proc_Exited;
                        }))
                        exitCleanupClaimed = true;
                    return;
                }

                // Keep the synchronous IWallpaper contract for current Core removal paths.
                // The worker does not depend on the dispatcher or the Exited callback.
                pending = shutdownTask = owned.StopAsync(
                    0, OwnedProcessShutdown.ForceWaitMilliseconds);
            }

            try
            {
                var outcome = pending.GetAwaiter().GetResult();
                Logger.Info($"Vlc{uniqueId}: Shutdown outcome: {outcome}");
                // A signalled retained handle proves exit even if Process.Exited is delayed.
                Proc_Exited(process, EventArgs.Empty);
                CleanupExited();
            }
            catch (Exception error)
            {
                Logger.Error(error, "standalone VLC owned process shutdown failed.");
                throw;
            }
            finally
            {
                lock (lifetimeGate)
                {
                    // A failure retains the handle for retry unless exit has independently been observed.
                    if (ReferenceEquals(shutdown, owned) && ReferenceEquals(shutdownTask, pending)
                        && (pending.IsCompletedSuccessfully || IsExited))
                    {
                        shutdown = null;
                        owned.Dispose();
                    }
                }
            }
        }

        public WallpaperType GetWallpaperType()
        {
            return Model.LivelyInfo.Type;
        }

        public void Pause()
        {
            //todo
        }

        public void Play()
        {
            //todo
        }

        public void SetPlaybackPos(float pos, PlaybackPosType type)
        {
            //todo
        }

        public void SetVolume(int volume)
        {
            //todo
        }

        public void SetMute(bool mute)
        {
            //todo
        }

        public async Task ShowAsync()
        {
            if (process is null)
                return;

            // A Process wrapper and its retained ownership are single-use.
            // Reject duplicate launch before entering the failure/termination path.
            launchGuard.Claim();

            try
            {
                CancellationToken startupToken;
                try
                {
                    lock (lifetimeGate)
                    {
                        if (stopRequested)
                            throw new OperationCanceledException("Wallpaper startup was stopped.");

                        starting = true;
                        try
                        {
                            startupToken = startupCancellation.Begin();
                            process.Exited += Proc_Exited;
                            WallpaperProcessLifetime.Start(process, Watchdog,
                                child => shutdown = OwnedProcessShutdown.Capture(child));
                            Pid = process.Id;
                        }
                        finally
                        {
                            starting = false;
                        }
                    }
                }
                finally
                {
                    if (IsExited)
                        CleanupExited();
                }

                var handle = await process.WaitForProcesWindow(timeOut, startupToken, true);
                startupToken.ThrowIfCancellationRequested();
                if (handle == IntPtr.Zero || stopRequested || IsExited || process.HasExited)
                    throw new InvalidOperationException(Properties.Resources.LivelyExceptionGeneral);
                Handle = handle;

                //Program ready!
                //TaskView crash fix
                WindowUtil.BorderlessWinStyle(Handle);
                WindowUtil.RemoveWindowFromTaskbar(Handle);

                startupToken.ThrowIfCancellationRequested();
                if (stopRequested || IsExited || process.HasExited)
                    throw new InvalidOperationException(Properties.Resources.LivelyExceptionGeneral);

                Loaded?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception startupError)
            {
                try { Terminate(); }
                catch (Exception shutdownError)
                {
                    throw new AggregateException("standalone VLC startup and shutdown failed.", startupError, shutdownError);
                }

                throw;
            }
            finally
            {
                // Window discovery and any startup delay have finished before disposal.
                startupCancellation.Complete();
            }
        }

        private void Proc_Exited(object sender, EventArgs e)
        {
            lock (lifetimeGate)
            {
                if (!exitObservation.TryClaim())
                    return;

                int? exitCode = null;
                try { exitCode = process.ExitCode; }
                catch (Exception ex) { Logger.Warn(ex, "Could not read standalone VLC exit code."); }
                isExited = true;
                startupCancellation.Cancel();
                Logger.Info($"Vlc{uniqueId}: Process exited with exit code: {exitCode}");
            }

            CleanupExited();
        }

        private void CleanupExited()
        {
            lock (lifetimeGate)
            {
                if (!IsExited || starting || exitCleanupClaimed)
                    return;

                exitCleanupClaimed = true;
                if (shutdown != null && (shutdownTask == null || shutdownTask.IsCompleted))
                {
                    shutdown.Dispose();
                    shutdown = null;
                }
                // Otherwise the stop caller releases the retained handle after the wait ends.
            }

            try
            {
                Watchdog?.Remove(process);
            }
            catch (Exception error)
            {
                Logger.Error(error, "standalone VLC watchdog release failed.");
            }
            finally
            {
                try
                {
                    process.Exited -= Proc_Exited;
                    process.Dispose();
                }
                catch (Exception error)
                {
                    Logger.Error(error, "Wallpaper process resource cleanup failed.");
                }
            }
            try { Exited?.Invoke(this, EventArgs.Empty); }
            catch (Exception error) { Logger.Error(error, "Wallpaper exit subscriber failed."); }
        }

        public Task ScreenCapture(string filePath)
        {
            throw new NotImplementedException();
        }

        public void SendMessage(IpcMessage obj)
        {
            //todo
        }

        public void Dispose()
        {
            // Process object is disposed in Exit event.
            Terminate();
        }
    }
}
