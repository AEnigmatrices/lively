using Lively.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using Lively.Grpc.Common.Proto.Display;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using System.Threading;

namespace Lively.Grpc.Client
{
    public class DisplayManagerClient : IDisplayManagerClient
    {
        public event EventHandler DisplayChanged;

        private readonly DisplaySnapshotState displays = new DisplaySnapshotState();
        public ReadOnlyCollection<DisplayMonitor> DisplayMonitors => displays.Current.Monitors;
        public DisplayMonitor PrimaryMonitor => displays.Current.Primary;
        public System.Drawing.Rectangle VirtulScreenBounds => displays.Current.Bounds;

        private readonly DisplayService.DisplayServiceClient client;
        private static readonly TimeSpan DisplayBudget = TimeSpan.FromSeconds(30);

        private static Task<T> InvokeAsync<T>(Func<CancellationToken, AsyncUnaryCall<T>> start, CancellationToken cancellationToken)
        {
            return BoundedCommandWait.RunAsync<T>(async token =>
            {
                using var call = start(token);
                return await call.ResponseAsync.ConfigureAwait(false);
            }, DisplayBudget, cancellationToken);
        }
        private readonly SemaphoreSlim displayChangedLock = new SemaphoreSlim(1, 1);
        private readonly SubscriptionLifetime displaySubscription;

        public DisplayManagerClient()
        {
            client = new DisplayService.DisplayServiceClient(ForkPipeChannel.Create());

            Task.Run(() => displays.RefreshAsync(() => GetScreens(CancellationToken.None),
                () => GetVirtualScreenBounds(CancellationToken.None), CancellationToken.None)).Wait();

            displaySubscription = new SubscriptionLifetime(SubscribeDisplayChangedStream,
                displayChangedLock.Dispose, error => Console.WriteLine("Display subscription stop failed: " + error.GetType().Name));
        }

        private async Task<List<DisplayMonitor>> GetScreens(CancellationToken cancellationToken)
        {
            var resp = await InvokeAsync(token => client.GetScreensAsync(new Empty(), cancellationToken: token), cancellationToken).ConfigureAwait(false);
            var monitors = new List<DisplayMonitor>();
            foreach (var screen in resp.Screens)
            {
                monitors.Add(new DisplayMonitor()
                {
                    DeviceId = screen.DeviceId,
                    DisplayName = screen.DisplayName,
                    DeviceName = screen.DeviceName,
                    HMonitor = new IntPtr(screen.HMonitor),
                    IsPrimary = screen.IsPrimary,
                    Index = screen.Index,
                    Bounds = new System.Drawing.Rectangle(
                        screen.Bounds.X,
                        screen.Bounds.Y,
                        screen.Bounds.Width,
                        screen.Bounds.Height),
                    WorkingArea = new System.Drawing.Rectangle(
                        screen.WorkingArea.X,
                        screen.WorkingArea.Y,
                        screen.WorkingArea.Width,
                        screen.WorkingArea.Height),

                });
            }
            return monitors;
        }

        private async Task<System.Drawing.Rectangle> GetVirtualScreenBounds(CancellationToken cancellationToken)
        {
            var resp = await InvokeAsync(token => client.GetVirtualScreenBoundsAsync(new Empty(), cancellationToken: token), cancellationToken).ConfigureAwait(false);
            var vsb = new System.Drawing.Rectangle(
                        resp.X,
                        resp.Y,
                        resp.Width,
                        resp.Height);
            return vsb;
        }

        private Task SubscribeDisplayChangedStream(CancellationToken token) =>
            SubscriptionLoop.RunAsync(ReadDisplayChangesAsync,
                retryToken => Task.Delay(TimeSpan.FromSeconds(1), retryToken),
                error => Console.WriteLine("Display subscription failed: " + error.GetType().Name), token);

        private async Task ReadDisplayChangesAsync(CancellationToken token)
        {
            using var call = client.SubscribeDisplayChanged(new Empty(), cancellationToken: token);

            // Resync after opening, including reconnects where notifications may have been missed.
            await RefreshDisplaysAsync(token).ConfigureAwait(false);
            while (!token.IsCancellationRequested &&
                await call.ResponseStream.MoveNext(token).ConfigureAwait(false))
            {
                await RefreshDisplaysAsync(token).ConfigureAwait(false);
            }
        }

        private async Task RefreshDisplaysAsync(CancellationToken token)
        {
            await displayChangedLock.WaitAsync(token).ConfigureAwait(false);
            try
            {
                await displays.RefreshAsync(() => GetScreens(token), () => GetVirtualScreenBounds(token), token).ConfigureAwait(false);
                if (!token.IsCancellationRequested)
                    DisplayChanged?.Invoke(this, EventArgs.Empty);
            }
            finally
            {
                displayChangedLock.Release();
            }
        }

        #region dispose

        protected virtual void Dispose(bool disposing)
        {
            if (disposing)
                _ = displaySubscription.Stop();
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
