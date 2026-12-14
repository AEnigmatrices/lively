using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Lively.Common;
using Lively.Common.Exceptions;
using Lively.Common.Helpers.Storage;
using Lively.Grpc.Common.Proto.Desktop;
using Lively.Models;
using Lively.Models.Enums;
using Lively.Models.Message;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Grpc.Client
{
    //TODO: don't catch exceptions, just throw.
    public class WinDesktopCoreClient : IDesktopCoreClient
    {
        public event EventHandler WallpaperChanged;
        public event EventHandler<Exception> WallpaperError;

        private readonly RpcMembershipSnapshot<WallpaperData> wallpapers = new RpcMembershipSnapshot<WallpaperData>();
        public ReadOnlyCollection<WallpaperData> Wallpapers => wallpapers.Current;
        public string BaseDirectory { get; private set; }
        public Version AssemblyVersion { get; private set; }
        public bool IsCoreInitialized { get; private set; }

        private readonly DesktopService.DesktopServiceClient client;
        private static readonly TimeSpan OrdinaryBudget = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan MutationBudget = TimeSpan.FromSeconds(120);
        private static readonly TimeSpan ScreenshotBudget = TimeSpan.FromSeconds(60);
        private readonly SemaphoreSlim wallpaperChangedLock = new SemaphoreSlim(1, 1);
        private readonly SubscriptionLifetime wallpaperSubscriptions;
        private readonly InteractiveCallLifetime interactiveCalls = new InteractiveCallLifetime(
            error => Console.WriteLine("Interactive RPC stop failed: " + error.GetType().Name));

        public WinDesktopCoreClient()
        {
            client = new DesktopService.DesktopServiceClient(ForkPipeChannel.Create());

            Task.Run(async () =>
            {
                await wallpapers.RefreshAsync(() => GetWallpapers(CancellationToken.None), CancellationToken.None).ConfigureAwait(false);
                var status = (await GetCoreStats().ConfigureAwait(false));
                BaseDirectory = status.BaseDirectory;
                AssemblyVersion = new Version(status.AssemblyVersion);
                IsCoreInitialized = status.IsCoreInitialized;
            }).Wait();

            wallpaperSubscriptions = new SubscriptionLifetime(token => Task.WhenAll(
                Task.Run(() => SubscribeWallpaperChangedStream(token)),
                Task.Run(() => SubscribeWallpaperErrorStream(token))),
                wallpaperChangedLock.Dispose, error => Console.WriteLine("Wallpaper subscription stop failed: " + error.GetType().Name));
        }

        private Task<GetCoreStatsResponse> GetCoreStats() => BoundedUnaryCall.RunAsync(token => client.GetCoreStatsAsync(new Empty(), cancellationToken: token), OrdinaryBudget);

        public async Task SetWallpaper(string livelyInfoPath, string monitorId)
        {
            var request = new SetWallpaperRequest
            {
                LivelyInfoPath = livelyInfoPath,
                MonitorId = monitorId,
                Type = LibraryItemCategory.Ready,
            };
            _ = await BoundedUnaryCall.RunAsync(token => client.SetWallpaperAsync(request, cancellationToken: token), MutationBudget);
        }

        public async Task SetWallpaper(LibraryModel item, DisplayMonitor display)
        {
            var request = new SetWallpaperRequest
            {
                LivelyInfoPath = item.LivelyInfoFolderPath,
                MonitorId = display.DeviceId,
            };
            _ = await BoundedUnaryCall.RunAsync(token => client.SetWallpaperAsync(request, cancellationToken: token), MutationBudget);
        }

        public async Task<bool> EditWallpaper(string livelyInfoPath)
        {
            var response = await interactiveCalls.RunAsync(token => client.EditWallpaperAsync(new EditWallpaperRequest()
            {
                LivelyInfoPath = livelyInfoPath
            }, cancellationToken: token));

            if (!interactiveCalls.IsStopping && response.Error != null)
                WallpaperError?.Invoke(this, GetException(response.Error));

            return response.IsSuccess;
        }

        public async Task<string> CreateWallpaper(string filePath, WallpaperType type, string arguments = null)
        {
            var response = await interactiveCalls.RunAsync(token => client.CreateWallpaperAsync(new CreateWallpaperRequest()
            {
                FilePath = filePath,
                Category = (WallpaperCategory)(int)type,
                Arguments = string.IsNullOrWhiteSpace(arguments) ? string.Empty : arguments,
            }, cancellationToken: token));

            if (!interactiveCalls.IsStopping && response.Error != null)
                WallpaperError?.Invoke(this, GetException(response.Error));

            return response.IsSuccess ? response.LivelyInfoPath : null;
        }

        private async Task<List<WallpaperData>> GetWallpapers(CancellationToken cancellationToken)
        {
            var resp = await BoundedFiniteStream.ReadAsync(token => client.GetWallpapers(new Empty(), cancellationToken: token), OrdinaryBudget, cancellationToken).ConfigureAwait(false);

            var wallpapers = new List<WallpaperData>();
            foreach (var item in resp)
            {
                cancellationToken.ThrowIfCancellationRequested();
                wallpapers.Add(new WallpaperData()
                {
                    LivelyInfoFolderPath = item.LivelyInfoPath,
                    LivelyPropertyCopyPath = item.PropertyCopyPath,
                    PreviewPath = item.PreviewPath,
                    ThumbnailPath = item.ThumbnailPath,
                    Category = (WallpaperType)(int)item.Category,
                    Display = new DisplayMonitor()
                    {
                        DeviceId = item.Screen.DeviceId,
                        DisplayName = item.Screen.DisplayName,
                        DeviceName = item.Screen.DeviceName,
                        HMonitor = new IntPtr(item.Screen.HMonitor),
                        IsPrimary = item.Screen.IsPrimary,
                        Index = item.Screen.Index,
                        Bounds = new System.Drawing.Rectangle(
                        item.Screen.Bounds.X,
                        item.Screen.Bounds.Y,
                        item.Screen.Bounds.Width,
                        item.Screen.Bounds.Height),
                        WorkingArea = new System.Drawing.Rectangle(
                        item.Screen.WorkingArea.X,
                        item.Screen.WorkingArea.Y,
                        item.Screen.WorkingArea.Width,
                        item.Screen.WorkingArea.Height),

                    },
                });
            }
            return wallpapers;
        }

        public async Task PreviewWallpaper(string livelyInfoPath)
        {
            await BoundedUnaryCall.RunAsync(token => client.PreviewWallpaperAsync(new PreviewWallpaperRequest() { LivelyInfoPath = livelyInfoPath }, cancellationToken: token), OrdinaryBudget);
        }

        public async Task CloseAllWallpapers()
        {
            await BoundedUnaryCall.RunAsync(token => client.CloseAllWallpapersAsync(new CloseAllWallpapersRequest(), cancellationToken: token), MutationBudget);
        }

        public async Task CloseWallpaper(WallpaperType type)
        {
            await BoundedUnaryCall.RunAsync(token => client.CloseWallpaperCategoryAsync(new CloseWallpaperCategoryRequest()
            {
                Category = (WallpaperCategory)((int)type)
            }, cancellationToken: token), MutationBudget);
        }

        public async Task CloseWallpaper(LibraryModel item)
        {
            await BoundedUnaryCall.RunAsync(token => client.CloseWallpaperLibraryAsync(new CloseWallpaperLibraryRequest()
            {
                LivelyInfoPath = item.LivelyInfoFolderPath
            }, cancellationToken: token), MutationBudget);
        }

        public async Task CloseWallpaper(DisplayMonitor monitor)
        {
            await BoundedUnaryCall.RunAsync(token => client.CloseWallpaperMonitorAsync(new CloseWallpaperMonitorRequest()
            {
                MonitorId = monitor.DeviceId
            }, cancellationToken: token), MutationBudget);
        }

        public void SendMessageWallpaper(LibraryModel obj, IpcMessage msg)
        {
            BoundedUnaryCall.RunAsync(token => client.SendMessageWallpaperAsync(new WallpaperMessageRequest()
            {
                MonitorId = string.Empty,
                LivelyInfoPath = obj.LivelyInfoFolderPath,
                Msg = JsonUtil.Serialize(msg),
            }, cancellationToken: token), OrdinaryBudget).GetAwaiter().GetResult();
        }

        public void SendMessageWallpaper(DisplayMonitor display, LibraryModel obj, IpcMessage msg)
        {
            BoundedUnaryCall.RunAsync(token => client.SendMessageWallpaperAsync(new WallpaperMessageRequest()
            {
                MonitorId = display.DeviceId,
                LivelyInfoPath = obj.LivelyInfoFolderPath,
                Msg = JsonUtil.Serialize(msg),
            }, cancellationToken: token), OrdinaryBudget).GetAwaiter().GetResult();
        }

        public async Task TakeScreenshot(string monitorId, string savePath)
        {
            await BoundedUnaryCall.RunAsync(token => client.TakeScreenshotAsync(new WallpaperScreenshotRequest()
            {
                MonitorId = monitorId,
                SavePath = savePath,
            }, cancellationToken: token), ScreenshotBudget);
        }

        private Task SubscribeWallpaperChangedStream(CancellationToken token) =>
            SubscriptionLoop.RunAsync(attemptToken => SubscriptionStream.ReadAsync(
                callToken => client.SubscribeWallpaperChanged(new Empty(), cancellationToken: callToken),
                RefreshWallpapersAsync, (_, messageToken) => RefreshWallpapersAsync(messageToken), attemptToken),
                retryToken => Task.Delay(TimeSpan.FromSeconds(1), retryToken),
                error => Console.WriteLine("Wallpaper change subscription failed: " + error.GetType().Name), token);

        private Task SubscribeWallpaperErrorStream(CancellationToken token) =>
            SubscriptionLoop.RunAsync(attemptToken => SubscriptionStream.ReadAsync(
                callToken => client.SubscribeWallpaperError(new Empty(), cancellationToken: callToken),
                _ => Task.CompletedTask, (response, messageToken) =>
                {
                    if (!messageToken.IsCancellationRequested)
                        WallpaperError?.Invoke(this, GetException(response));
                    return Task.CompletedTask;
                }, attemptToken),
                retryToken => Task.Delay(TimeSpan.FromSeconds(1), retryToken),
                error => Console.WriteLine("Wallpaper error subscription failed: " + error.GetType().Name), token);

        private async Task RefreshWallpapersAsync(CancellationToken token)
        {
            await wallpaperChangedLock.WaitAsync(token).ConfigureAwait(false);
            try
            {
                await wallpapers.RefreshAsync(() => GetWallpapers(token), token).ConfigureAwait(false);
                if (!token.IsCancellationRequested)
                    WallpaperChanged?.Invoke(this, EventArgs.Empty);
            }
            finally
            {
                wallpaperChangedLock.Release();
            }
        }

        private static Exception GetException(WallpaperErrorResponse error)
        {
            return error.Error switch
            {
                ErrorCategory.Workerw => new WorkerWException(error.ErrorMsg),
                ErrorCategory.WallpaperNotFound => new WallpaperNotFoundException(error.ErrorMsg),
                ErrorCategory.WallpaperNotAllowed => new WallpaperNotAllowedException(error.ErrorMsg),
                ErrorCategory.WallpaperPluginNotFound => new WallpaperPluginNotFoundException(error.ErrorMsg),
                ErrorCategory.WallpaperPluginFail => new WallpaperPluginException(error.ErrorMsg),
                ErrorCategory.WallpaperPluginMediaCodecMissing => new WallpaperPluginMediaCodecException(error.ErrorMsg),
                ErrorCategory.ScreenNotFound => new ScreenNotFoundException(error.ErrorMsg),
                ErrorCategory.WallpaperWebview2NotFound => new WallpaperWebView2NotFoundException(error.ErrorMsg),
                ErrorCategory.WallpaperFileError => new WallpaperFileException(error.ErrorMsg),
                _ => new Exception(error.ErrorMsg),
            };
        }

        #region dispose

        protected virtual void Dispose(bool disposing)
        {
            if (disposing)
            {
                _ = interactiveCalls.Stop();
                _ = wallpaperSubscriptions.Stop();
            }
        }

        public void Dispose()
        {
            // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
            Dispose(disposing: true);
            GC.SuppressFinalize(this);
        }

        #endregion //dispose
    }
}
