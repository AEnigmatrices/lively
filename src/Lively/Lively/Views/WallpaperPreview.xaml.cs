using Lively.Common.Helpers;
using Lively.Common.Helpers.Pinvoke;
using Lively.Common.Services;
using Lively.Core;
using Lively.Extensions;
using Lively.Factories;
using Lively.Models;
using Lively.Models.Enums;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;

namespace Lively.Views
{
    public partial class WallpaperPreview : Window
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
        private readonly LibraryModel model;
        private readonly DisplayMonitor display;
        private readonly WallpaperArrangement arrangement;
        private readonly TaskCompletionSource loadingTaskCompletionSource = new();
        private readonly PreviewPlayerLifetime<IWallpaper> lifetime = new();
        private bool attached;

        private readonly IWallpaperPluginFactory wallpaperFactory;
        private readonly IUserSettingsService userSettings;

        public WallpaperPreview(LibraryModel model,
            DisplayMonitor display,
            WallpaperArrangement arrangement,
            bool isAutoLoad = true)
        {
            userSettings = App.Services.GetRequiredService<IUserSettingsService>();
            wallpaperFactory = App.Services.GetRequiredService<IWallpaperPluginFactory>();
            this.model = model;
            this.display = display;
            this.arrangement = arrangement;

            InitializeComponent();
            this.Title = model.Title;

            if (isAutoLoad)
                _ = LoadWallpaperAsync();
        }

        public async Task LoadWallpaperAsync()
        {
            try { await LoadWallpaperForScreensaverAsync(); }
            catch (Exception error) { Logger.Error(error, "Wallpaper preview load failed."); }
        }

        internal Task LoadWallpaperForScreensaverAsync()
        {
            Dispatcher.VerifyAccess();
            return lifetime.LoadAsync(LoadWallpaperCoreAsync);
        }

        private async Task LoadWallpaperCoreAsync()
        {
            try
            {
                await loadingTaskCompletionSource.Task;
                var wallpaper = wallpaperFactory.CreateWallpaper(model,
                    display,
                    arrangement,
                    isWindowed: true);
                lifetime.Own(wallpaper);
                await wallpaper.ShowAsync();

                //Attach wp hwnd to border ui element.
                this.SetProgramToFramework(wallpaper.Handle, PreviewBorder);
                attached = true;
                //Fix for wallpaper overlapping window bordere in high dpi screens.
                this.Width += 1;
            }
            finally
            {
                LoadingPanel.Visibility = Visibility.Collapsed;
            }
        }

        public void SetWallpaperVolume(int volume)
        {
            Dispatcher.VerifyAccess();
            if (lifetime.LoadSucceeded && !lifetime.CleanupStarted)
                lifetime.Player?.SetVolume(volume);
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            loadingTaskCompletionSource.TrySetResult();
        }

        private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            var wallpaper = lifetime.Player;
            if (wallpaper is null || !attached || lifetime.CleanupStarted)
                return;

            var item = PreviewBorder.GetAbsolutePlacement(true);
            NativeMethods.POINT pts = new NativeMethods.POINT() { X = (int)item.Left, Y = (int)item.Top };
            if (NativeMethods.ScreenToClient(new WindowInteropHelper(this).Handle, ref pts))
            {
                NativeMethods.SetWindowPos(wallpaper.Handle, 1, pts.X, pts.Y, (int)item.Width, (int)item.Height, 0 | 0x0010);
            }
            this.Title = $"{(int)item.Width}x{(int)item.Height} - {model.Title}";
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!lifetime.TryCleanup(
                wallpaper =>
                {
                    // Preserve best-effort detachment; native return semantics
                    // require separate interop review. Skip absent handles.
                    var handle = wallpaper.Handle;
                    if (handle != IntPtr.Zero)
                        WindowUtil.TrySetParent(handle, IntPtr.Zero);
                },
                wallpaper => wallpaper.Close(),
                wallpaper => wallpaper.Dispose(),
                out var errors))
                e.Cancel = true;

            foreach (var error in errors)
                Logger.Error(error, "Wallpaper preview cleanup stage failed.");
        }
    }
}
