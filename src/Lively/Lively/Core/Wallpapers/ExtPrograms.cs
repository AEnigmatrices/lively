using Lively.Common.Extensions;
using Lively.Common.Helpers;
using Lively.Models;
using Lively.Models.Enums;
using Lively.Models.Message;
using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

using Lively.Core.Watchdog;

namespace Lively.Core.Wallpapers
{
    public class ExtPrograms : IWallpaper, IProcessBackedWallpaper
    {
        public UInt32 SuspendCnt { get; set; }

        public bool IsLoaded => Handle != IntPtr.Zero;

        public WallpaperType Category => Model.LivelyInfo.Type;

        public LibraryModel Model { get; }

        public IntPtr Handle { get; private set; }

        public IntPtr InputHandle => Handle;

        public int? Pid { get; private set; } = null;

        public DisplayMonitor Screen { get; set; }

        public string LivelyPropertyCopyPath => null;

        public bool IsExited => isExited;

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

        /// <summary>
        /// Launch Program(.exe) Unity, godot.. as wallpaper.
        /// </summary>
        /// <param name="path">Path to program exe</param>
        /// <param name="model">Wallpaper data</param>
        /// <param name="display">Screen metadata</param>
        /// <param name="timeOut">Time to wait for program to be ready(in milliseconds)</param>
        public ExtPrograms(string path, LibraryModel model, DisplayMonitor display, int timeOut = 20000)
        {
            // Unity flags
            //-popupwindow removes from taskbar
            //-fullscreen disable fullscreen mode if set during compilation (lively is handling resizing window instead).
            //Alternative flags:
            //Unity attaches to workerw by itself; Problem: Process window handle is returning zero.
            //Examples: "-parentHWND " + workerw.ToString();// + " -popupwindow" + " -;
            //"-popupwindow -screen-fullscreen 0";
            this.process = new Process()
            {
                EnableRaisingEvents = true,
                StartInfo = new()
                {
                    FileName = path,
                    UseShellExecute = false,
                    WorkingDirectory = System.IO.Path.GetDirectoryName(path),
                    Arguments = model.LivelyInfo.Arguments,
                }
            };
            this.Model = model;
            this.Screen = display;
            this.timeOut = timeOut;
            SuspendCnt = 0;

            //for logging purpose
            uniqueId = globalCount++;
        }

        // Preserve the existing immediate-stop policy for external executables.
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
                Logger.Info($"Program{uniqueId}: Shutdown outcome: {outcome}");
                // A signalled retained handle proves exit even if Process.Exited is delayed.
                Proc_Exited(process, EventArgs.Empty);
                CleanupExited();
            }
            catch (Exception error)
            {
                Logger.Error(error, "external program owned process shutdown failed.");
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

        public void Pause()
        {
            if (process != null)
            {
                //method 0, issue: does not work with every pgm
                //NativeMethods.DebugActiveProcess((uint)Proc.Id);

                //method 1, issue: resume taking time ?!
                //NativeMethods.NtSuspendProcess(Proc.Handle);

                //method 2, issue: deadlock/thread issue
                /*
                try
                {
                    ProcessSuspend.SuspendAllThreads(this);
                    //thread buggy noise otherwise?!
                    VolumeMixer.SetApplicationMute(Proc.Id, true);
                }
                catch { }
                */
            }
        }

        public void Play()
        {
            if (process != null)
            {
                //method 0, issue: does not work with every pgm
                //NativeMethods.DebugActiveProcessStop((uint)Proc.Id);

                //method 1, issue: resume taking time ?!
                //NativeMethods.NtResumeProcess(Proc.Handle);

                //method 2, issue: deadlock/thread issue
                /*
                try
                {
                    ProcessSuspend.ResumeAllThreads(this);
                    //thread buggy noise otherwise?!
                    VolumeMixer.SetApplicationMute(Proc.Id, false);
                }
                catch { }
                */
            }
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

                var handle = await process.WaitForProcessOrGameWindow(Category, timeOut, startupToken, true);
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
                    throw new AggregateException("external program startup and shutdown failed.", startupError, shutdownError);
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
                catch (Exception ex) { Logger.Warn(ex, "Could not read external program exit code."); }
                isExited = true;
                startupCancellation.Cancel();
                Logger.Info($"Program{uniqueId}: Process exited with exit code: {exitCode}");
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
                Logger.Error(error, "external program watchdog release failed.");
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

        public void SetVolume(int volume)
        {
            if (stopRequested || IsExited)
                return;

            try
            {
                VolumeMixerUtil.SetApplicationVolume(process.Id, volume);
            }
            catch { }
        }

        public void SetMute(bool mute)
        {
            //todo
        }

        public void SetPlaybackPos(float pos, PlaybackPosType type)
        {
            //todo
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
