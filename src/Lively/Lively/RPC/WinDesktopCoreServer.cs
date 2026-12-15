using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Lively.Common;
using Lively.Common.Helpers.Archive;
using Lively.Common.Exceptions;
using Lively.Common.Factories;
using Lively.Common.Helpers.Files;
using Lively.Common.JsonConverters;
using Lively.Common.Services;
using Lively.Core;
using Lively.Core.Display;
using Lively.Extensions;
using Lively.Factories;
using Lively.Grpc.Common.Proto.Desktop;
using Lively.Models.Enums;
using Lively.Models.Message;
using Lively.Views;
using Newtonsoft.Json;
using NLog;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace Lively.RPC
{
    internal class WinDesktopCoreServer : DesktopService.DesktopServiceBase
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        private readonly IRunnerService runner;
        private readonly IDesktopCore desktopCore;
        private readonly IRunnerService runnerService;
        private readonly IDisplayManager displayManager;
        private readonly IUserSettingsService userSettings;
        private readonly IWindowService windowService;
        private readonly IWallpaperLibraryFactory wallpaperLibraryFactory;
        private readonly IWallpaperPluginFactory wallpaperFactory;
        private readonly RpcServerLifetime rpcLifetime;
        private readonly InteractiveWallpaperSession interactiveSession = new InteractiveWallpaperSession();

        public WinDesktopCoreServer(IDesktopCore desktopCore,
            IRunnerService runner,
            IRunnerService runnerService,
            IDisplayManager displayManager,
            IUserSettingsService userSettings,
            IWindowService windowService,
            IWallpaperPluginFactory wallpaperFactory,
            IWallpaperLibraryFactory wallpaperLibraryFactory,
            RpcServerLifetime rpcLifetime)
        {
            this.runner = runner;
            this.desktopCore = desktopCore;
            this.runnerService = runnerService;
            this.displayManager = displayManager;
            this.userSettings = userSettings;
            this.windowService = windowService;
            this.wallpaperFactory = wallpaperFactory;
            this.wallpaperLibraryFactory = wallpaperLibraryFactory;
            this.rpcLifetime = rpcLifetime;
        }

        public override Task<GetCoreStatsResponse> GetCoreStats(Empty _, ServerCallContext context)
        {
            return Task.FromResult(new GetCoreStatsResponse()
            {
                BaseDirectory = AppDomain.CurrentDomain.BaseDirectory,
                AssemblyVersion = Assembly.GetExecutingAssembly().GetName().Version.ToString(),
                IsCoreInitialized = desktopCore.DesktopWorkerW != IntPtr.Zero,
            });
        }

        public override async Task<Empty> SetWallpaper(SetWallpaperRequest request, ServerCallContext context)
        {
            try
            {
                var lm = wallpaperLibraryFactory.CreateFromDirectory(WallpaperMetadataPolicy.RequireManagedEntry(request.LivelyInfoPath));
                var display = displayManager.DisplayMonitors.FirstOrDefault(x => x.DeviceId == request.MonitorId);
                await desktopCore.SetWallpaperAsync(lm, display ?? displayManager.PrimaryDisplayMonitor);
            }
            catch (Exception e)
            {
                Logger.Error(e.ToString());
            }

            return await Task.FromResult(new Empty());
        }

        public override async Task<CreateWallpaperResponse> CreateWallpaper(CreateWallpaperRequest request, ServerCallContext context)
        {
            using var cancellation = rpcLifetime.LinkCancellation(context.CancellationToken);
            var token = cancellation.Token;
            if (token.IsCancellationRequested)
                throw new RpcException(new Status(StatusCode.Cancelled, "Wallpaper session cancelled."));
            using var session = interactiveSession.TryEnter(token);
            if (session == null)
                return new CreateWallpaperResponse
                {
                    IsSuccess = false,
                    Error = new WallpaperErrorResponse
                    {
                        Error = ErrorCategory.General,
                        ErrorMsg = "Another wallpaper creation or editing session is active."
                    }
                };

            bool isSuccess = false;
            IWallpaper wallpaper = null;
            WallpaperErrorResponse error = null;
            string wallpaperDirectory = null;
            string libraryRoot = null;
            string creationStage = null;
            try
            {
                token.ThrowIfCancellationRequested();
                runner.SetBusyUI(true);
                token.ThrowIfCancellationRequested();
                libraryRoot = StartupStoragePolicy.RequireDefaultLibrary(userSettings.Settings.WallpaperDir);
                creationStage = InteractiveWallpaperStorage.Allocate(libraryRoot);
                token.ThrowIfCancellationRequested();
                _ = wallpaperLibraryFactory.CreateWallpaperPackage(request.FilePath, creationStage, (WallpaperType)request.Category);
                token.ThrowIfCancellationRequested();
                var model = wallpaperLibraryFactory.CreateFromDirectory(InteractiveWallpaperStorage.RequireStage(libraryRoot, creationStage));
                wallpaper = wallpaperFactory.CreateWallpaper(model,
                    displayManager.PrimaryDisplayMonitor,
                    WallpaperArrangement.per,
                    isWindowed: true);

                // Closing since absolute location can be changed to relative.
                token.ThrowIfCancellationRequested();
                await desktopCore.CloseWallpaperAsync(model);
                token.ThrowIfCancellationRequested();
                await wallpaper.ShowAsync();
                token.ThrowIfCancellationRequested();
                var accepted = await windowService.ShowWallpaperDialogWindowAsync(wallpaper, token, creationStage);
                if (accepted)
                {
                    // Once a save is accepted, finish publication even if the
                    // client cancellation arrives. Never move a directory
                    // while its preview player may still be using it.
                    var finishedPlayer = wallpaper;
                    wallpaper = null;
                    if (!InteractiveWallpaperSession.CleanupPlayer(finishedPlayer.Close, finishedPlayer.Dispose, ex => Logger.Error(ex)))
                        throw new IOException("Preview player cleanup failed; wallpaper creation is retained in staging.");
                    wallpaperDirectory = InteractiveWallpaperStorage.Publish(libraryRoot, creationStage);
                    isSuccess = true;
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw new RpcException(new Status(StatusCode.Cancelled, "Wallpaper session cancelled."));
            }
            catch (Exception ex)
            {
                error = new()
                {
                    ErrorMsg = ex.Message ?? string.Empty,
                    Error = GetError(ex)
                };
                Logger.Error(ex);
            }
            finally
            {
                try
                {
                    if (wallpaper != null)
                        InteractiveWallpaperSession.CleanupPlayer(wallpaper.Close, wallpaper.Dispose, ex => Logger.Error(ex));

                    if (!isSuccess && creationStage != null)
                        Logger.Info($"Unpublished wallpaper creation retained at: {creationStage}");
                }
                finally
                {
                    InteractiveWallpaperSession.TryCleanup(() => runner.SetBusyUI(false), ex => Logger.Error(ex));
                }
            }

            return await Task.FromResult(new CreateWallpaperResponse()
            {
                IsSuccess = isSuccess,
                LivelyInfoPath = wallpaperDirectory ?? string.Empty,
                Error = error
            });
        }

        public override async Task<EditWallpaperResponse> EditWallpaper(EditWallpaperRequest request, ServerCallContext context)
        {
            using var cancellation = rpcLifetime.LinkCancellation(context.CancellationToken);
            var token = cancellation.Token;
            if (token.IsCancellationRequested)
                throw new RpcException(new Status(StatusCode.Cancelled, "Wallpaper session cancelled."));
            using var session = interactiveSession.TryEnter(token);
            if (session == null)
                return new EditWallpaperResponse
                {
                    IsSuccess = false,
                    Error = new WallpaperErrorResponse
                    {
                        Error = ErrorCategory.General,
                        ErrorMsg = "Another wallpaper creation or editing session is active."
                    }
                };

            var isSuccess = false;
            IWallpaper wallpaper = null;
            WallpaperErrorResponse error = null;
            try
            {
                token.ThrowIfCancellationRequested();
                runner.SetBusyUI(true);
                token.ThrowIfCancellationRequested();
                var model = wallpaperLibraryFactory.CreateFromDirectory(WallpaperMetadataPolicy.RequireManagedEntry(request.LivelyInfoPath));
                wallpaper = wallpaperFactory.CreateWallpaper(model,
                    displayManager.PrimaryDisplayMonitor,
                    WallpaperArrangement.per,
                    isWindowed: true);

                // Closing since absolute location can be changed to relative.
                token.ThrowIfCancellationRequested();
                await desktopCore.CloseWallpaperAsync(model);
                token.ThrowIfCancellationRequested();
                await wallpaper.ShowAsync();
                token.ThrowIfCancellationRequested();
                isSuccess = await windowService.ShowWallpaperDialogWindowAsync(wallpaper, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw new RpcException(new Status(StatusCode.Cancelled, "Wallpaper session cancelled."));
            }
            catch (Exception ex)
            {
                error = new()
                {
                    ErrorMsg = ex.Message ?? string.Empty,
                    Error = GetError(ex)
                };
                Logger.Error(ex);
            }
            finally 
            {
                try
                {
                    if (wallpaper != null)
                        InteractiveWallpaperSession.CleanupPlayer(wallpaper.Close, wallpaper.Dispose, ex => Logger.Error(ex));
                }
                finally
                {
                    InteractiveWallpaperSession.TryCleanup(() => runner.SetBusyUI(false), ex => Logger.Error(ex));
                }
            }

            return await Task.FromResult(new EditWallpaperResponse()
            {
                IsSuccess = isSuccess,
                Error = error
            });
        }

        public override async Task GetWallpapers(Empty _, IServerStreamWriter<GetWallpapersResponse> responseStream, ServerCallContext context)
        {
            using var cancellation = rpcLifetime.LinkCancellation(context.CancellationToken);
            var token = cancellation.Token;
            try
            {
                foreach (var wallpaper in desktopCore.Wallpapers)
                {
                    token.ThrowIfCancellationRequested();
                    var item = new GetWallpapersResponse()
                    {
                        LivelyInfoPath = wallpaper.Model.LivelyInfoFolderPath,
                        Screen = new ScreenData()
                        {
                            DeviceId = wallpaper.Screen.DeviceId,
                            DeviceName = wallpaper.Screen.DeviceName,
                            DisplayName = wallpaper.Screen.DisplayName,
                            HMonitor = wallpaper.Screen.HMonitor.ToInt32(),
                            IsPrimary = wallpaper.Screen.IsPrimary,
                            Index = wallpaper.Screen.Index,
                            WorkingArea = new Rectangle()
                            {
                                X = wallpaper.Screen.WorkingArea.X,
                                Y = wallpaper.Screen.WorkingArea.Y,
                                Width = wallpaper.Screen.WorkingArea.Width,
                                Height = wallpaper.Screen.WorkingArea.Height
                            },
                            Bounds = new Rectangle()
                            {
                                X = wallpaper.Screen.Bounds.X,
                                Y = wallpaper.Screen.Bounds.Y,
                                Width = wallpaper.Screen.Bounds.Width,
                                Height = wallpaper.Screen.Bounds.Height
                            }
                        },
                        ThumbnailPath = wallpaper.Model.ThumbnailPath ?? string.Empty,
                        PreviewPath = wallpaper.Model.PreviewClipPath ?? string.Empty,
                        PropertyCopyPath = wallpaper.LivelyPropertyCopyPath ?? string.Empty,
                        Category = (WallpaperCategory)(int)wallpaper.Category
                    };
                    await responseStream.WriteAsync(item);
                }
                token.ThrowIfCancellationRequested();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw new RpcException(new Status(StatusCode.Cancelled, "Wallpaper enumeration cancelled."));
            }
            catch (Exception e)
            {
                Logger.Error(e);
                throw new RpcException(new Status(StatusCode.Internal, "Wallpaper enumeration failed."));
            }
        }

        public override Task<Empty> PreviewWallpaper(PreviewWallpaperRequest request, ServerCallContext context)
        {
            try
            {
                var lm = wallpaperLibraryFactory.CreateFromDirectory(WallpaperMetadataPolicy.RequireManagedEntry(request.LivelyInfoPath));
                _ = Application.Current.Dispatcher.Invoke(DispatcherPriority.Normal, new ThreadStart(delegate
                  {
                      var preview = new WallpaperPreview(lm, userSettings.Settings.SelectedDisplay, userSettings.Settings.WallpaperArrangement) {
                          // Default incase UI not running.
                          WindowStartupLocation = WindowStartupLocation.CenterScreen,
                      };
                      preview.Show();
                      // Center preview relative to UI.
                      if (runnerService.IsVisibleUI)
                          preview.CenterToWindow(runnerService.HwndUI);
                      // Re-activate incase launching wallpaper loses focus.
                      preview.Activate();
                  }));
            }
            catch (Exception e)
            {
                Logger.Error(e.ToString());
            }
            return Task.FromResult(new Empty());
        }

        public override async Task<Empty> CloseAllWallpapers(CloseAllWallpapersRequest request, ServerCallContext context)
        {
            await desktopCore.CloseAllWallpapersAsync();
            return new Empty();
        }

        public override async Task<Empty> CloseWallpaperMonitor(CloseWallpaperMonitorRequest request, ServerCallContext context)
        {
            var display = displayManager.DisplayMonitors.FirstOrDefault(x => x.DeviceId == request.MonitorId);
            if (display != null)
            {
                await desktopCore.CloseWallpaperAsync(display);
            }
            return new Empty();
        }

        public override async Task<Empty> CloseWallpaperLibrary(CloseWallpaperLibraryRequest request, ServerCallContext context)
        {
            try
            {
                var lm = wallpaperLibraryFactory.CreateFromDirectory(WallpaperMetadataPolicy.RequireManagedEntry(request.LivelyInfoPath));
                await desktopCore.CloseWallpaperAsync(lm);
            }
            catch (Exception e)
            {
                Logger.Error(e.ToString());
            }

            return new Empty();
        }

        public override async Task<Empty> CloseWallpaperCategory(CloseWallpaperCategoryRequest request, ServerCallContext context)
        {
            try
            {
                await desktopCore.CloseWallpaperAsync((WallpaperType)((int)request.Category));
            }
            catch (Exception e)
            {
                Debug.WriteLine(e.ToString());
            }
            return new Empty();
        }

        public override async Task SubscribeWallpaperChanged(Empty _, IServerStreamWriter<Empty> responseStream, ServerCallContext context)
        {
            using var cancellation = rpcLifetime.LinkCancellation(context.CancellationToken);
            var token = cancellation.Token;
            try
            {
                await ServerChangeStream.RunAsync(
                    handler => desktopCore.WallpaperChanged += handler,
                    handler => desktopCore.WallpaperChanged -= handler,
                    () => responseStream.WriteAsync(new Empty()), token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // Normal subscription cancellation.
            }
            catch (Exception e)
            {
                Logger.Error(e);
                throw new RpcException(new Status(StatusCode.Internal, "Change subscription failed."));
            }
        }

        public override async Task SubscribeWallpaperError(Empty _, IServerStreamWriter<WallpaperErrorResponse> responseStream, ServerCallContext context)
        {
            using var cancellation = rpcLifetime.LinkCancellation(context.CancellationToken);
            var token = cancellation.Token;
            try
            {
                await ServerErrorStream.RunAsync(
                    handler => desktopCore.WallpaperError += handler,
                    handler => desktopCore.WallpaperError -= handler,
                    error => responseStream.WriteAsync(new WallpaperErrorResponse
                    {
                        ErrorMsg = error.Message ?? string.Empty,
                        Error = GetError(error)
                    }), 64, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // Normal subscription cancellation.
            }
            catch (ServerErrorStreamOverflowException)
            {
                Logger.Warn("Wallpaper error subscription exceeded pending notification capacity.");
                throw new RpcException(new Status(StatusCode.ResourceExhausted, "Wallpaper error subscription overflow."));
            }
            catch (Exception e)
            {
                Logger.Error(e);
                throw new RpcException(new Status(StatusCode.Internal, "Wallpaper error subscription failed."));
            }
        }

        public override Task<Empty> SendMessageWallpaper(WallpaperMessageRequest request, ServerCallContext context)
        {
            var obj = JsonConvert.DeserializeObject<IpcMessage>(request.Msg, new JsonSerializerSettings()
            {
                Converters = {
                    new IpcMessageConverter()
                }}
            );

            if (string.IsNullOrEmpty(request.MonitorId))
            {
                desktopCore.SendMessageWallpaper(request.LivelyInfoPath, obj);
            }
            else
            {
                var display = displayManager.DisplayMonitors.FirstOrDefault(x => x.DeviceId == request.MonitorId);
                desktopCore.SendMessageWallpaper(display, request.LivelyInfoPath, obj);
            }
            return Task.FromResult(new Empty());
        }

        public override async Task<Empty> TakeScreenshot(WallpaperScreenshotRequest request, ServerCallContext context)
        {
            try
            {
                var wallpapers = desktopCore.Wallpapers;
                switch (userSettings.Settings.WallpaperArrangement)
                {
                    case WallpaperArrangement.per:
                        {
                            var wallpaper = wallpapers.FirstOrDefault(x => request.MonitorId == x.Screen.DeviceId);
                            if (wallpaper is not null)
                            {
                                await wallpaper.ScreenCapture(request.SavePath);
                            }
                        }
                        break;
                    case WallpaperArrangement.span:
                    case WallpaperArrangement.duplicate:
                        if (wallpapers.Count != 0)
                        {
                            await wallpapers[0].ScreenCapture(request.SavePath);
                        }
                        break;
                }
            }
            catch(Exception e)
            {
                Logger.Error(e);
            }
            return await Task.FromResult(new Empty());
        }

        private static ErrorCategory GetError(Exception ex)
        {
            return ex switch
            {
                WorkerWException _ => ErrorCategory.Workerw,
                WallpaperNotAllowedException _ => ErrorCategory.WallpaperNotAllowed,
                WallpaperNotFoundException _ => ErrorCategory.WallpaperNotFound,
                WallpaperPluginException _ => ErrorCategory.WallpaperPluginFail,
                WallpaperPluginNotFoundException _ => ErrorCategory.WallpaperPluginNotFound,
                WallpaperPluginMediaCodecException _ => ErrorCategory.WallpaperPluginMediaCodecMissing,
                ScreenNotFoundException _ => ErrorCategory.ScreenNotFound,
                WallpaperWebView2NotFoundException _ => ErrorCategory.WallpaperWebview2NotFound,
                WallpaperFileException _ => ErrorCategory.WallpaperFileError,
                _ => ErrorCategory.General,
            };
        }
    }
}
