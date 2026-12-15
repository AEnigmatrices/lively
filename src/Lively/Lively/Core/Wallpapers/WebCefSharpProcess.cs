using Lively.Common;
using Lively.Common.Exceptions;
using Lively.Common.Extensions;
using Lively.Common.Helpers.Pinvoke;
using Lively.Common.JsonConverters;
using Lively.Models;
using Lively.Models.Enums;
using Lively.Models.Message;
using Newtonsoft.Json;
using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using Lively.Core.Watchdog;

namespace Lively.Core.Wallpapers
{
    public class WebCefSharpProcess : IWallpaper, IProcessBackedWallpaper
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

        public event EventHandler Exited;
        public event EventHandler Loaded;

        public bool IsLoaded { get; private set; } = false;

        public WallpaperType Category => Model.LivelyInfo.Type;

        public LibraryModel Model { get; }

        public IntPtr Handle => windowReadiness.Handle;

        public IntPtr InputHandle => windowReadiness.InputHandle;

        public int? Pid { get; private set; } = null;

        public DisplayMonitor Screen { get; set; }

        public string LivelyPropertyCopyPath { get; }

        public bool IsExited => isExited;

        public WebCefSharpProcess(string path,
            LibraryModel model,
            DisplayMonitor display,
            string livelyPropertyPath,
            string debugPort,
            bool diskCache,
            AppTheme theme,
            int volume,
            string audioVisualizerId = null)
        {
            //Streams can also use browser.
            var isWeb = model.LivelyInfo.Type == WallpaperType.url || model.LivelyInfo.Type == WallpaperType.web || model.LivelyInfo.Type == WallpaperType.webaudio;
            LivelyPropertyCopyPath = isWeb ? livelyPropertyPath : null;

            var cmdArgs = new StringBuilder();
            cmdArgs.Append(" --wallpaper-url " + "\"" + path + "\"");
            cmdArgs.Append(" --wallpaper-color-scheme " + theme + " ");
            cmdArgs.Append(" --wallpaper-display " + "\"" + display.DeviceId + "\"");
            cmdArgs.Append(" --wallpaper-property " + "\"" + LivelyPropertyCopyPath + "\"");
            cmdArgs.Append(" --wallpaper-volume " + volume);
            cmdArgs.Append(" --wallpaper-geometry " + display.Bounds.Width + "x" + display.Bounds.Height);
            //--audio false Issue: https://github.com/commandlineparser/commandline/issues/702
            cmdArgs.Append(model.LivelyInfo.Type == WallpaperType.webaudio ? " --wallpaper-audio true" : " ");
            cmdArgs.Append(!string.IsNullOrEmpty(audioVisualizerId) ? " --wallpaper-audio-id " + audioVisualizerId : " ");
            cmdArgs.Append(!string.IsNullOrWhiteSpace(debugPort) ? " --wallpaper-debug " + debugPort : " ");
            cmdArgs.Append(model.LivelyInfo.Type == WallpaperType.url || model.LivelyInfo.Type == WallpaperType.videostream ? " --wallpaper-type online" : " --wallpaper-type local");
            cmdArgs.Append(diskCache && model.LivelyInfo.Type == WallpaperType.url ? " --wallpaper-cache " + "\"" + Path.Combine(Constants.CommonPaths.TempCefDir, "Lively.PlayerCefSharp", display.Index.ToString()) + "\"" : " ");
            if (TryParseUserCommandArgs(model.LivelyInfo.Arguments, out string parsedArgs))
                cmdArgs.Append(" " + parsedArgs);

            this.process = new Process
            {
                EnableRaisingEvents = true,
                StartInfo = new ProcessStartInfo
                {
                    Arguments = cmdArgs.ToString(),
                    FileName = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Constants.PlayerPartialPaths.CefSharpPath),
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = false,
                    UseShellExecute = false,
                    StandardInputEncoding = Encoding.UTF8,
                    //StandardOutputEncoding = Encoding.UTF8,
                    WorkingDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Constants.PlayerPartialPaths.CefSharpDir)
                },
            };
            this.Model = model;
            this.Screen = display;

            //for logging purpose
            uniqueId = globalCount++;
        }

        public void Pause()
        {
            if (!IsContentReady)
                return;

            SendMessage(new LivelySuspendCmd()); //"{\"Type\":7}"
        }

        public void Play()
        {
            if (!IsContentReady)
                return;

            SendMessage(new LivelyResumeCmd()); //"{\"Type\":8}"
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
                    throw new AggregateException("CefSharp startup and shutdown failed.", startupError, shutdownError);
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

                int? exitCode = null;
                try { exitCode = process.ExitCode; }
                catch (Exception ex) { Logger.Warn(ex, "Could not read CefSharp exit code."); }
                // Preserve invalid-parameter (87) startup error.
                windowReadiness.TryFail(exitCode == 87
                    ? new WallpaperPluginException("Error initializing. Unknown options are passed.")
                    : new InvalidOperationException(Properties.Resources.LivelyExceptionGeneral));
                isExited = true;
                stopped.TrySetResult();
                Logger.Info($"Cef{uniqueId}: Process exited with exit code: {exitCode}");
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
                Logger.Error(error, "CefSharp watchdog release failed.");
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
            // EOF can precede Exited; preserve the specialized exit error.
            // If the child stays alive without stdout, the window deadline resolves startup.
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
                    Logger.Error($"Cef{uniqueId}: Ipc parse error: {e.Data}.\n\nException: {ex.Message}");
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
                                Logger.Info($"Cef{uniqueId}: {msg.Message}");
                                break;
                            case ConsoleMessageType.error:
                                Logger.Error($"Cef{uniqueId}: {msg.Message}");
                                break;
                            case ConsoleMessageType.console:
                                Logger.Info($"Cef{uniqueId}: {msg.Message}");
                                break;
                        }
                        break;
                    default:
                        Logger.Info($"Cef{uniqueId}: {e.Data}");
                        break;
                }

                // Process message
                switch (obj.Type)
                {
                    case MessageType.msg_hwnd:
                        if (!stopRequested && !windowReadiness.IsCompleted && !IsExited)
                        {
                            try
                            {
                                // Preserve the existing browser child-window and top-level-window discovery.
                                var handle = new IntPtr(((LivelyMessageHwnd)obj).Hwnd);
                                if (handle == IntPtr.Zero)
                                    throw new InvalidOperationException("Browser reported an empty window handle.");

                                var inputHandle = NativeMethods.FindWindowEx(handle, IntPtr.Zero, "Chrome_WidgetWin_1", null);
                                var windowHandle = process.GetProcessWindow(true);
                                windowReadiness.TrySetHandles(windowHandle, inputHandle);
                            }
                            catch (Exception ie)
                            {
                                windowReadiness.TryFail(ie);
                            }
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

        // Preserve the existing immediate-stop policy: simultaneous Cef.Shutdown()
        // calls historically crashed. Graceful renderer shutdown needs native acceptance.
        public void Close() => Terminate();

        public void Terminate()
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
                    0, OwnedProcessShutdown.ForceWaitMilliseconds);
            }

            try
            {
                var outcome = pending.GetAwaiter().GetResult();
                Logger.Info($"Cef{uniqueId}: Shutdown outcome: {outcome}");
                // A signalled retained handle proves exit even if Process.Exited is delayed.
                Proc_Exited(process, EventArgs.Empty);
                CleanupExited();
            }
            catch (Exception error)
            {
                Logger.Error(error, "CefSharp owned process shutdown failed.");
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

        public void SetVolume(int volume)
        {
            SendMessage(new LivelyVolumeCmd() { Volume = volume });
        }

        public void SetMute(bool mute)
        {
            //todo
        }

        public void SetPlaybackPos(float pos, PlaybackPosType type)
        {
            if (pos == 0 && type != PlaybackPosType.relativePercent)
            {
                SendMessage(new LivelyReloadCmd());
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
                    Logger.Warn(error, "Cef screenshot response parse failed.");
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

            Logger.Info($"Cef{uniqueId}: Taking screenshot: {outputPath}");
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

        public void Dispose()
        {
            // Process object is disposed in Exit event.
            Terminate();
        }

        private async Task WaitForContentReadyAsync(TimeSpan timeout)
        {
            await PlayerOutputRequest.WaitUntilReadyAsync(contentReadyTcs.Task, stopped.Task, timeout);
        }

        /// <summary>
        /// Backward compatibility, appends --wallpaper to arguments if required.
        /// </summary>
        private static bool TryParseUserCommandArgs(string args, out string result)
        {
            if (string.IsNullOrWhiteSpace(args))
            {
                result = null;
                return false;
            }

            var words = args.Split(' ');
            for (int i = 0; i < words.Length; i++)
            {
                if (words[i].StartsWith("--"))
                {
                    words[i] = string.Concat("--wallpaper-", words[i].AsSpan(2));
                }
            }
            result = string.Join(" ", words);
            return true;
        }
    }
}