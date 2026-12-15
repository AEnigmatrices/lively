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
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Lively.ViewModels
{
    public partial class LibraryPreviewViewModel : ObservableObject
    {
        public event EventHandler<bool> OnWindowCloseRequested;
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
        private PreviewDialogState dialogState = new PreviewDialogState(CancellationToken.None);
        private string creationStage;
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
        [NotifyCanExecuteChangedFor(nameof(StartCommand))]
        private bool isProcessing = false;

        [ObservableProperty]
        private double currentProgress;

        [ObservableProperty]
        private string saveError;

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(StartCommand))]
        private bool isSaveBlocked;

        public IWallpaper Wallpaper { get; set; }

        public Size CaptureArea { get; set; }

        public Rect CapturePosition { get; set; }

        internal void InitializeDialogCancellation(CancellationToken token, string creationStage = null)
        {
            dialogState = new PreviewDialogState(token);
            this.creationStage = creationStage;
        }

        internal void RequestCancellation()
        {
            if (dialogState.CancellationRequested)
                Cancel();
        }

        internal void MarkDialogClosed() => dialogState.MarkClosed();

        private bool CanStart() => !IsProcessing && !IsSaveBlocked;

        [RelayCommand(CanExecute = nameof(CanStart))]
        private async Task Start()
        {
            if (IsSaveBlocked)
                return;
            if (!dialogState.TryBeginSave())
            {
                RequestCancellation();
                return;
            }

            bool committed = false;
            try
            {
                IsProcessing = true;
                SaveError = string.Empty;
                CurrentProgress = 0;
                var modelPath = Wallpaper.Model.LivelyInfoFolderPath;
                string destPath;
                if (creationStage == null)
                    destPath = WallpaperMetadataPolicy.RequireManagedEntry(modelPath);
                else
                {
                    // The creation stage is supplied by the owning Core RPC
                    // session, not by a wallpaper or a public playback request.
                    var root = StartupStoragePolicy.RequireDefaultLibrary(userSettings.Settings.WallpaperDir);
                    destPath = InteractiveWallpaperStorage.RequireStage(root, creationStage);
                    if (!string.Equals(destPath, modelPath, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Preview model does not match its creation stage.");
                }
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
                committed = true;
                Wallpaper.Model.LivelyInfo = metadata;
            }
            catch (Exception error)
            {
                Logger.Error(error);
                if (!committed && !dialogState.CancellationRequested)
                {
                    // An incomplete or unconfirmed rollback must not admit
                    // another copy against an uncertain directory state.
                    IsSaveBlocked = error is AggregateException;
                    SaveError = IsSaveBlocked
                        ? "Wallpaper save could not be confirmed. Close this preview before trying again."
                        : "Wallpaper save failed. Check the source files and try again.";
                }
            }
            finally
            {
                var outcome = dialogState.FinishSave(committed);
                IsProcessing = false;
                if (outcome.HasValue)
                    OnWindowCloseRequested?.Invoke(this, outcome.Value);
            }
        }

        [RelayCommand(CanExecute = nameof(CanCancel))]
        private void Cancel()
        {
            if (dialogState.TryCancel())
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
