using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lively.Common.Extensions;
using Lively.Common.Factories;
using Lively.Common.Helpers.Archive;
using Lively.Common.Services;
using Lively.Core;
using Lively.Helpers;
using Lively.Models;
using Lively.Models.Enums;
using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;

namespace Lively.ViewModels
{
    public partial class LibraryPreviewViewModel : ObservableObject
    {
        public event EventHandler<bool> OnWindowCloseRequested;
        private readonly IUserSettingsService userSettings;
        private readonly IWallpaperLibraryFactory wallpaperLibraryFactory;

        // Animated preview parameters, ref: 1. 30c,120s 2. 15c, 90s
        private readonly int previewAnimationDelay = 1000 * 1 / 30; //in milliseconds (1/fps)
        private readonly int previewSaveAnimationDelay = 1000 * 1 / 120;
        private readonly int previewTotalFrames = 60;

        public LibraryPreviewViewModel(IUserSettingsService userSettings, IWallpaperLibraryFactory wallpaperLibraryFactory)
        {
            this.userSettings = userSettings;
            this.wallpaperLibraryFactory = wallpaperLibraryFactory;
        }

        [ObservableProperty]
        private string title;

        [ObservableProperty]
        private string description;

        [ObservableProperty]
        private string author;

        [ObservableProperty]
        private string url;

        [ObservableProperty]
        private bool isUserEditable = true;

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(CancelCommand))]
        private bool isProcessing = false;

        [ObservableProperty]
        private double currentProgress;

        public IWallpaper Wallpaper { get; set; }

        public Size CaptureArea { get; set; }

        public Rect CapturePosition { get; set; }

        [RelayCommand]
        private async Task Start()
        {
            try
            {
                IsProcessing = true;
                var destPath = WallpaperMetadataPolicy.RequireManagedEntry(Wallpaper.Model.LivelyInfoFolderPath);
                var thumbnailPath = WallpaperFileTransfer.NewAssetPath(destPath, ".jpg");
                var previewPath = WallpaperFileTransfer.NewAssetPath(destPath, ".gif");
                var createPreview = userSettings.Settings.GifCapture && Wallpaper.Category != WallpaperType.picture;

                // Keep previous images and metadata until new capture completes.
                await CreateThumbnailAndPreview(CaptureArea, CapturePosition,
                    thumbnailPath, previewPath, previewAnimationDelay,
                    previewSaveAnimationDelay, previewTotalFrames, createPreview,
                    new Progress<int>(percent => CurrentProgress = percent - 1));

                var old = Wallpaper.Model.LivelyInfo;
                var metadata = new LivelyInfoModel(old)
                {
                    AppVersion = old.AppVersion,
                    Title = Title, Author = Author, Desc = Description, Contact = Url,
                    Thumbnail = old.IsAbsolutePath ? thumbnailPath : Path.GetFileName(thumbnailPath),
                    Preview = !createPreview ? null : (old.IsAbsolutePath ? previewPath : Path.GetFileName(previewPath))
                };
                if (metadata.IsAbsolutePath)
                    await wallpaperLibraryFactory.ConvertAbsoluteToRelativePathAsync(metadata, destPath);
                else
                    WallpaperFileTransfer.WriteMetadata(destPath, metadata, true);
                Wallpaper.Model.LivelyInfo = metadata;
            }
            finally 
            {
                IsProcessing = false;
            }
            OnWindowCloseRequested?.Invoke(this, true);
        }

        [RelayCommand(CanExecute = nameof(CanCancel))]
        private void Cancel()
        {
            OnWindowCloseRequested?.Invoke(this, false);
        }

        private bool CanCancel() => !IsProcessing;

        public void LoadModel(LivelyInfoModel model)
        {
            Title = model.Title;
            Author = model.Author;
            Description = model.Desc;
            Url = model.Contact;
        }

        private static async Task CreateThumbnailAndPreview(Size area,
            Rect pos,
            string thumbnailFilePath,
            string previewFilePath,
            int previewAnimationDelay,
            int previewSaveAnimationDelay,
            int previewTotalFrames,
            bool isCreatePreview,
            IProgress<int>? progress)
        {
            // Thumbnail art
            CaptureScreen.CopyScreen(
               thumbnailFilePath,
               (int)pos.Left,
               (int)pos.Top,
               (int)area.Width,
               (int)area.Height);

            // Animated preview art
            if (isCreatePreview)
            {
                // Window is locked in position during capture, capture position does not need to be updated.
                await CaptureScreen.CaptureGif(
                       previewFilePath,
                       (int)pos.Left,
                       (int)pos.Top,
                       (int)pos.Width,
                       (int)pos.Height,
                       previewAnimationDelay,
                       previewSaveAnimationDelay,
                       previewTotalFrames,
                       progress);
            }
        }

    }
}
