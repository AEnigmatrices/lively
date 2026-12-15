using Google.Protobuf.WellKnownTypes;
using Lively.Common;
using Lively.Common.Exceptions;
using Lively.Common.JsonConverters;
using Lively.Models;
using Lively.Models.Enums;
using Lively.Models.Message;
using Microsoft.Extensions.Primitives;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using Lively.Core.Watchdog;

namespace Lively.Core.Wallpapers
{
    public class VideoLibVlcPlayer : IWallpaper, IProcessBackedWallpaper
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
        private readonly PlayerWindowReadiness windowReadiness = new();
        private readonly TaskCompletionSource contentReadyTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private bool IsContentReady => !stopRequested && !IsExited && contentReadyTcs.Task.IsCompletedSuccessfully;
        private readonly Process process;
        private readonly TaskCompletionSource stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly object lifetimeGate = new();
        private readonly WallpaperLaunchGuard launchGuard = new();
        private readonly PlayerInputStream inputStream = new(error =>
            Logger.Error(error, "Wallpaper input stream disposal failed."));
        internal PlayerInputStream InputStream => inputStream;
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
        private int currentVolume = 0;
        private bool isMuted;

        public event EventHandler Exited;
        public event EventHandler Loaded;

        public bool IsLoaded { get; private set; } = false;

        public bool IsExited => isExited;

        public WallpaperType Category => Model.LivelyInfo.Type;

        public LibraryModel Model { get; }

        public IntPtr Handle => windowReadiness.Handle;

        public IntPtr InputHandle { get; private set; }

        public int? Pid { get; private set; } = null;

        public DisplayMonitor Screen { get; set; }

        public string LivelyPropertyCopyPath { get; }

        public VideoLibVlcPlayer(string path,
            LibraryModel model,
            DisplayMonitor display,
            string livelyPropertyPath,
            AppTheme theme,
            int volume,
            bool isHwAccel = true)
        {
            LivelyPropertyCopyPath = livelyPropertyPath;

            StringBuilder cmdArgs = new();
            cmdArgs.Append(" --wallpaper-path " + "\"" + path + "\"");
            cmdArgs.Append(" --wallpaper-property " + "\"" + LivelyPropertyCopyPath + "\"");
            cmdArgs.Append(isHwAccel ? " --wallpaper-hardware-decoding true" :  " ");
            cmdArgs.Append(" --wallpaper-color-scheme " + theme + " ");
            cmdArgs.Append(" --wallpaper-geometry " + display.Bounds.Width + "x" + display.Bounds.Height);
            cmdArgs.Append(" --wallpaper-volume 0");

            this.process = new Process
            {
                EnableRaisingEvents = true,
                StartInfo = new ProcessStartInfo
                {
                    Arguments = cmdArgs.ToString(),
                    FileName = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Constants.PlayerPartialPaths.LibVlcPath),
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = false,
                    UseShellExecute = false,
                    StandardInputEncoding = Encoding.UTF8,
                    //StandardOutputEncoding = Encoding.UTF8,
                    WorkingDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Constants.PlayerPartialPaths.LibVlcDir)
                },
            };
            this.Model = model;
            this.Screen = display;

            //for logging purpose
            uniqueId = globalCount++;
        }

        public void Close() => Stop(graceful: true);

        public void Terminate() => Stop(graceful: false);

        private void Stop(bool graceful)
        {
            Task<OwnedShutdownOutcome> pending;
            OwnedProcessShutdown owned;
            lock (lifetimeGate)
            {
                stopRequested = true;
                stopped.TrySetResult();
                windowReadiness.TryFail(new OperationCanceledException("Wallpaper startup was stopped."));
                owned = shutdown;
                if (owned == null)
                {
                    // A never-launched Process cannot raise Exited. Release its resources
                    // without dropping an associated live process or its watchdog entry.
                    if (!starting && !exitCleanupClaimed &&
                        WallpaperProcessLifetime.DisposeIfUnstarted(process, () =>
                        {
                            process.Exited -= Proc_Exited;
                            process.OutputDataReceived -= Proc_OutputDataReceived;
                            _ = inputStream.Seal();
                        }))
                        exitCleanupClaimed = true;
                    return;
                }

                // Keep the synchronous IWallpaper contract for current Core removal paths.
                // The worker does not depend on the dispatcher or the Exited callback.
                pending = shutdownTask = owned.StopAsync(
                    graceful ? OwnedProcessShutdown.GraceMilliseconds : 0,
                    OwnedProcessShutdown.ForceWaitMilliseconds,
                    graceful ? SendCloseRequest : null,
                    error => Logger.Warn(error, "VLC close request failed."));
            }

            try
            {
                var outcome = pending.GetAwaiter().GetResult();
                Logger.Info($"libVlc{uniqueId}: Shutdown outcome: {outcome}");
                // A signalled retained handle proves exit even if Process.Exited is delayed.
                Proc_Exited(process, EventArgs.Empty);
                CleanupExited();
            }
            catch (Exception error)
            {
                Logger.Error(error, "VLC owned process shutdown failed.");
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

        private void SendCloseRequest()
        {
            inputStream.TryWriteLine(JsonConvert.SerializeObject(new LivelyCloseCmd()),
                () => !IsExited);
        }

        public void Play()
        {
            SendMessage(new LivelyResumeCmd());
        }

        public void Pause()
        {
            SendMessage(new LivelySuspendCmd());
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
                try
                {
                    lock (lifetimeGate)
                    {
                        if (stopRequested)
                            throw new OperationCanceledException("Wallpaper startup was stopped.");

                        starting = true;
                        try
                        {
                            process.Exited += Proc_Exited;
                            process.OutputDataReceived += Proc_OutputDataReceived;
                            WallpaperProcessLifetime.Start(process, Watchdog,
                                child => shutdown = OwnedProcessShutdown.Capture(child));
                            Pid = process.Id;
                            inputStream.Attach(process.StandardInput);
                            process.BeginOutputReadLine();
                        }
                        finally
                        {
                            starting = false;
                        }
                    }
                }
                finally
                {
                    // Exited can be raised synchronously while the process is being registered.
                    if (IsExited)
                        CleanupExited();
                }

                await windowReadiness.WaitAsync(PlayerWindowReadiness.StartupTimeout);
                if (stopRequested || IsExited || process.HasExited)
                    throw new InvalidOperationException(Properties.Resources.LivelyExceptionGeneral);
            }
            catch (Exception startupError)
            {
                try { Terminate(); }
                catch (Exception shutdownError)
                {
                    throw new AggregateException("VLC startup and shutdown failed.", startupError, shutdownError);
                }

                throw;
            }
        }

        private void Proc_Exited(object sender, EventArgs e)
        {
            lock (lifetimeGate)
            {
                if (!exitObservation.TryClaim())
                    return;

                // Preserve exit code 87 before cleanup disposes the Process.
                int? exitCode = null;
                try { exitCode = process.ExitCode; }
                catch (Exception ex) { Logger.Warn(ex, "Could not read VLC exit code."); }
                windowReadiness.TryFail(exitCode == 87
                    ? new WallpaperPluginException("Error initializing. Unknown options are passed.")
                    : new InvalidOperationException(Properties.Resources.LivelyExceptionGeneral));
                isExited = true;
                stopped.TrySetResult();
                Logger.Info($"libVlc{uniqueId}: Process exited with exit code: {exitCode}");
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
                _ = inputStream.Seal();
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
                Logger.Error(error, "VLC watchdog release failed.");
            }
            finally
            {
                try
                {
                    process.Exited -= Proc_Exited;
                    process.OutputDataReceived -= Proc_OutputDataReceived;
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

        private async void Proc_OutputDataReceived(object sender, DataReceivedEventArgs e)
        {
            // EOF can precede Exited. Let Exited preserve its specialized error code;
            // if the child stays alive without stdout, the readiness deadline still fails startup.
            if (e.Data is null)
                return;
            if (!string.IsNullOrEmpty(e.Data))
            {
                IpcMessage obj = null;
                try
                {
                    obj = JsonConvert.DeserializeObject<IpcMessage>(e.Data, new JsonSerializerSettings() { Converters = { new IpcMessageConverter() } });
                }
                catch (Exception ex)
                {
                    Logger.Error($"libVlc{uniqueId}: Ipc parse error: {e.Data}.\n\nException: {ex.Message}");
                }

                if (obj is null)
                    return;

                // Log message
                switch (obj.Type)
                {
                    case MessageType.msg_console:
                        var msg = obj as LivelyMessageConsole;
                        switch (msg.Category)
                        {
                            case ConsoleMessageType.log:
                                Logger.Info($"libVlc{uniqueId}: {msg.Message}");
                                break;
                            case ConsoleMessageType.error:
                                Logger.Error($"libVlc{uniqueId}: {msg.Message}");
                                break;
                            case ConsoleMessageType.console:
                                Logger.Info($"libVlc{uniqueId}: {msg.Message}");
                                break;
                        }
                        break;
                    default:
                        Logger.Info($"libVlc{uniqueId}: {e.Data}");
                        break;
                }

                // Process message
                switch (obj.Type)
                {
                    case MessageType.msg_hwnd:
                        try
                        {
                            windowReadiness.TrySetHandle(new IntPtr(((LivelyMessageHwnd)obj).Hwnd));
                        }
                        catch (Exception ie)
                        {
                            windowReadiness.TryFail(ie);
                        }
                        break;
                    case MessageType.msg_wploaded:
                        if (!stopRequested && !IsExited && !IsLoaded && (!windowReadiness.IsCompleted || windowReadiness.IsReady))
                        {
                            IsLoaded = true;
                            Loaded?.Invoke(this, EventArgs.Empty);

                            // Wait before pausing or other internal fn since some pages can have transition.
                            await Task.Delay(1000);
                            if (!stopRequested && !IsExited)
                                contentReadyTcs.TrySetResult();
                        }
                        break;
                }
            }
        }

        public async Task ScreenCapture(string filePath)
        {
            await WaitForContentReadyAsync(TimeSpan.FromSeconds(5));

            var outputPath = Path.GetExtension(filePath) != ".jpg" ? filePath + ".jpg" : filePath;
            var request = new PlayerOutputRequest(line =>
            {
                IpcMessage obj;
                try
                {
                    obj = JsonConvert.DeserializeObject<IpcMessage>(line, new JsonSerializerSettings() { Converters = { new IpcMessageConverter() } });
                }
                catch (JsonException error)
                {
                    Logger.Warn(error, "libVlc screenshot response parse failed.");
                    return false;
                }

                if (obj is not LivelyMessageScreenshot msg || msg.Type != MessageType.msg_screenshot
                    || msg.FileName != Path.GetFileName(outputPath))
                    return false;
                if (!msg.Success)
                    throw new InvalidOperationException("Failed to take screenshot.");
                return true;
            });
            DataReceivedEventHandler handler = (_, e) => request.Observe(e.Data);

            Logger.Info($"libVlc{uniqueId}: Taking screenshot: {outputPath}");
            await request.RunAsync(
                () => process.OutputDataReceived += handler,
                () => process.OutputDataReceived -= handler,
                () => SendMessage(new LivelyScreenshotCmd()
                {
                    FilePath = outputPath,
                    Format = ScreenshotFormat.jpeg,
                    Delay = 0
                }), stopped.Task, TimeSpan.FromSeconds(5), lifetime: inputStream.OutputSends);
        }

        private void SendMessage(string msg)
        {
            if (stopRequested || IsExited)
                return;

            try
            {
                inputStream.TryWriteLine(msg, () => !stopRequested && !IsExited);
            }
            catch (Exception e)
            {
                Logger.Error($"Stdin write fail: {e.Message}");
            }
        }

        public void SendMessage(IpcMessage obj)
        {
            SendMessage(JsonConvert.SerializeObject(obj));
        }

        public void SetVolume(int volume)
        {
            currentVolume = volume;

            if (!isMuted)
                SendMessage(new LivelyVolumeCmd() { Volume = volume });
        }

        public void SetMute(bool mute)
        {
            // We use mute as part of LivelyProperties, so workaround.
            isMuted = mute;
            if (isMuted)
                SendMessage(new LivelyVolumeCmd() { Volume = 0 });
            else
                SendMessage(new LivelyVolumeCmd { Volume = currentVolume });
        }

        public void SetPlaybackPos(float pos, PlaybackPosType type)
        {
            if (pos == 0 && type != PlaybackPosType.relativePercent)
                SendMessage(new LivelyReloadCmd());
        }

        private async Task WaitForContentReadyAsync(TimeSpan timeout)
        {
            await PlayerOutputRequest.WaitUntilReadyAsync(contentReadyTcs.Task, stopped.Task, timeout);
        }

        public void Dispose()
        {
            // Process object is disposed in Exit event.
            Terminate();
        }
    }
}
