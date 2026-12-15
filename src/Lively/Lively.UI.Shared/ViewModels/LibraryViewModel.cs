using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.WinUI.Collections;
using Lively.Common;
using Lively.Common.Extensions;
using Lively.Common.Factories;
using Lively.Common.Helpers;
using Lively.Common.Helpers.Archive;
using Lively.Common.Helpers.Files;
using Lively.Common.Helpers.Storage;
using Lively.Common.Services;
using Lively.Gallery.Client;
using Lively.Grpc.Client;
using Lively.Models;
using Lively.Models.Enums;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.UI.Shared.ViewModels
{
    public partial class LibraryViewModel : ObservableObject
    {
        public bool IsWorking => downloading.Count != 0;
        public EventHandler<string> WallpaperDeleted;
        public event EventHandler<string> WallpaperDownloadFailed;
        public event EventHandler<string> WallpaperDownloadCompleted;
        public event EventHandler<(string, float, float, float)> WallpaperDownloadProgress;

        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
        private readonly List<(string, CancellationTokenSource)> downloading = new();
        private readonly SemaphoreSlim semaphoreSlimInstallLock = new SemaphoreSlim(1, 1);
        private readonly List<string> wallpaperScanFolders;

        private readonly IDispatcherService dispatcher;
        private readonly IDesktopCoreClient desktopCore;
        private readonly IUserSettingsClient userSettings;
        private readonly IWallpaperLibraryFactory wallpaperLibraryFactory;
        private readonly IDisplayManagerClient displayManager;
        private readonly IMediaFormatConverter mediaFormatConverter;
        private readonly IDialogService dialogService;
        private readonly IFileService fileService;
        private readonly GalleryClient galleryClient;

        private readonly IResourceService i18n;
        private TaskCompletionSource<LibraryModel> selectionTaskCompletionSource;

        public LibraryViewModel(IWallpaperLibraryFactory wallpaperLibraryFactory, 
            IDesktopCoreClient desktopCore,
            IDisplayManagerClient displayManager,
            IUserSettingsClient userSettings,
            IDialogService dialogService,
            IDispatcherService dispatcher,
            IResourceService i18n,
            IFileService fileService,
            IMediaFormatConverter mediaFormatConverter,
            GalleryClient galleryClient)
        {
            this.wallpaperLibraryFactory = wallpaperLibraryFactory;
            this.mediaFormatConverter = mediaFormatConverter;
            this.desktopCore = desktopCore;
            this.displayManager = displayManager;
            this.userSettings = userSettings;
            this.dialogService = dialogService;
            this.dispatcher = dispatcher;
            this.fileService = fileService;
            this.galleryClient = galleryClient;

            this.i18n = i18n;

            wallpaperScanFolders = new List<string>
            {
                Path.Combine(userSettings.Settings.WallpaperDir, Constants.CommonPartialPaths.WallpaperInstallDir),
                Path.Combine(userSettings.Settings.WallpaperDir, Constants.CommonPartialPaths.WallpaperInstallTempDir)
            };

            LibraryItemsFiltered = new AdvancedCollectionView(LibraryItems, false);
            LibraryItemsFiltered.SortDescriptions.Add(new SortDescription("Title", SortDirection.Ascending));
            using (LibraryItemsFiltered.DeferRefresh())
            {
                foreach (var item in ScanWallpaperFolders(wallpaperScanFolders))
                {
                    LibraryItems.Add(item);
                }
            }

            LibrarySelectionMode = userSettings.Settings.RememberSelectedScreen ? "Single" : "None";
            //Select already running item when UI program is started again..
            UpdateSelectedWallpaper();

            desktopCore.WallpaperChanged += DesktopCore_WallpaperChanged;
            i18n.CultureChanged += I18n_CultureChanged;
        }

        [ObservableProperty]
        private AdvancedCollectionView libraryItemsFiltered;

        [ObservableProperty]
        private ObservableCollection<LibraryModel> libraryItems = new();

        private LibraryModel _selectedItem;
        public LibraryModel SelectedItem
        {
            get => _selectedItem;
            set
            {
                if (!userSettings.Settings.RememberSelectedScreen)
                    return;

                if (value != null && value.IsReadyToSet)
                {
                    var wallpapers = desktopCore.Wallpapers.Where(x => x.LivelyInfoFolderPath.Equals(value.LivelyInfoFolderPath, StringComparison.OrdinalIgnoreCase));
                    if (wallpapers.Any())
                    {
                        switch (userSettings.Settings.WallpaperArrangement)
                        {
                            case WallpaperArrangement.per:
                                if (!wallpapers.Any(x => userSettings.Settings.SelectedDisplay.Equals(x.Display)))
                                {
                                    desktopCore.SetWallpaper(value, userSettings.Settings.SelectedDisplay);
                                }
                                break;
                            case WallpaperArrangement.span:
                                //Wallpaper already set!
                                break;
                            case WallpaperArrangement.duplicate:
                                //Wallpaper already set!
                                break;
                        }
                    }
                    else
                    {
                        desktopCore.SetWallpaper(value, userSettings.Settings.SelectedDisplay);
                    }
                }
                SetProperty(ref _selectedItem, value);
            }
        }

        [ObservableProperty]
        private string librarySelectionMode = "Single";

        [RelayCommand]
        private async Task LibraryClick(LibraryModel model)
        {
            if (IsSelectionOnlyMode)
            {
                selectionTaskCompletionSource?.TrySetResult(model);
                return;
            }

            if (model is null || userSettings.Settings.RememberSelectedScreen || !model.IsReadyToSet)
                return;

            var monitor = displayManager.DisplayMonitors.Count == 1 || userSettings.Settings.WallpaperArrangement != WallpaperArrangement.per ?
                displayManager.DisplayMonitors.FirstOrDefault(x => x.IsPrimary) : await dialogService.ShowDisplayChooseDialogAsync();
            if (monitor is not null)
                await desktopCore.SetWallpaper(model, monitor);
        }

        private bool _isSelectionOnlyMode;
        public bool IsSelectionOnlyMode
        {
            get => _isSelectionOnlyMode;
            set
            {
                if (!value && userSettings.Settings.RememberSelectedScreen)
                {
                    LibrarySelectionMode = "Single";
                    //Updating library selected item.
                    UpdateSelectedWallpaper();
                }
                else
                {
                    LibrarySelectionMode = "None";
                }
                SetProperty(ref _isSelectionOnlyMode, value);
            }
        }

        public async Task<LibraryModel> SelectItem()
        {
            if (LibraryItems.Count == 0)
                return null;

            selectionTaskCompletionSource = new TaskCompletionSource<LibraryModel>();

            try
            {
                IsSelectionOnlyMode = true;
                return await selectionTaskCompletionSource.Task;
            }
            finally
            {
                IsSelectionOnlyMode = false;
                selectionTaskCompletionSource = null;
            }
        }

        [RelayCommand]
        private void SelectItemCancel()
        {
            selectionTaskCompletionSource?.TrySetResult(null);
        }

        [RelayCommand]
        private void CancelDownload(LibraryModel model)
        {
            CancelDownload(model.LivelyInfo.Id);
        }

        [ObservableProperty]
        private bool isBusy;

        private void DesktopCore_WallpaperChanged(object sender, EventArgs e)
        {
            dispatcher.TryEnqueue(UpdateSelectedWallpaper);
        }

        /// <summary>
        /// Update library selected item based on selected display.
        /// </summary>
        public void UpdateSelectedWallpaper()
        {
            if (userSettings.Settings.WallpaperArrangement == WallpaperArrangement.span && desktopCore.Wallpapers.Count > 0)
            {
                SelectedItem = LibraryItems.FirstOrDefault(x => x.IsReadyToSet && desktopCore.Wallpapers[0].LivelyInfoFolderPath.Equals(x.LivelyInfoFolderPath, StringComparison.OrdinalIgnoreCase));
            }
            else
            {
                var wallpaper = desktopCore.Wallpapers.FirstOrDefault(x => userSettings.Settings.SelectedDisplay.Equals(x.Display));
                SelectedItem = LibraryItems.FirstOrDefault(x => x.IsReadyToSet && x.LivelyInfoFolderPath.Equals(wallpaper?.LivelyInfoFolderPath, StringComparison.OrdinalIgnoreCase));
            }
        }

        #region public methods

        /// <summary>
        /// Stop if running and move wallpaper to retained recovery storage.<br>
        /// (To be called from UI thread.)</br>
        /// </summary>
        /// <param name="obj"></param>
        /// <returns></returns>
        public async Task WallpaperDelete(LibraryModel obj, bool unsubscribe = true)
        {
            if (obj.IsDownloading && unsubscribe)
            {
                CancelDownload(obj.LivelyInfo.Id);
                return;
            }

            // A removal request must target an actual managed library item.
            if (!LibraryItems.Contains(obj))
                throw new InvalidOperationException("Wallpaper is not a current library entry.");
            var root = StartupStoragePolicy.RequireDefaultLibrary(userSettings.Settings.WallpaperDir);
            var entry = WallpaperMetadataPolicy.RequireManagedEntry(obj.LivelyInfoFolderPath);
            await desktopCore.CloseWallpaper(obj);
            var retained = await Task.Run(() => ManagedWallpaperStorage.RetireEntry(root, entry));
            Logger.Info($"Wallpaper removed from library and retained at: {retained}");

            if (SelectedItem == obj)
                SelectedItem = null;
            LibraryItems.Remove(obj);
            WallpaperDeleted?.Invoke(this, obj.LivelyInfo.Id);
            // Preserve associated customization data; no Gallery operations.
        }

        public async Task WallpaperExport(LibraryModel libraryItem, string saveFile)
        {
            if (!LibraryItems.Contains(libraryItem))
                throw new InvalidOperationException("Wallpaper is not a current library entry.");
            var entry = WallpaperMetadataPolicy.RequireManagedEntry(libraryItem.LivelyInfoFolderPath);
            if (!string.Equals(Path.GetExtension(saveFile), ".zip", StringComparison.OrdinalIgnoreCase))
                saveFile += ".zip";
            await Task.Run(() => ZipCreate.ExportWallpaper(entry, saveFile));
        }

        public async Task WallpaperShowOnDisk(LibraryModel libraryItem)
        {
            string folderPath =
                libraryItem.LivelyInfo.Type == WallpaperType.url || libraryItem.LivelyInfo.Type == WallpaperType.videostream
                ? libraryItem.LivelyInfoFolderPath : libraryItem.FilePath;
            await fileService.OpenFolderAsync(folderPath);
        }

        public void CancelDownload(string id)
        {
            var item = downloading.Find(x => x.Item1 == id);
            if (item.Item1 != default)
            {
                item.Item2?.Cancel();
                downloading.Remove(item);
            }
        }

        ///<see cref="AddWallpaperGallery(ILibraryModel)"/>
        public void CancelAllDownloads()
        {
            foreach (var item in downloading)
            {
                item.Item2?.Cancel();
            }
        }

        public Task AddWallpaperGallery(GalleryModel obj) =>
            Task.FromException(new NotSupportedException("Gallery is disabled in this fork."));

        public Task<LibraryModel> AddWallpaperFile(string filePath, bool autoSetWallpaper) =>
            AddWallpaperFile(filePath, autoSetWallpaper, CancellationToken.None);

        private async Task<LibraryModel> AddWallpaperFile(string filePath, bool autoSetWallpaper, CancellationToken cancellation)
        {
            if (FileTypes.IsWallpaperPackageExtension(filePath))
            {
                await semaphoreSlimInstallLock.WaitAsync(cancellation);
                try
                {
                    // Until custom library relocation is verified, do not write
                    // archive content into an arbitrary configured destination.
                    var root = WallpaperArchiveInstaller.RequireDefaultLibrary(userSettings.Settings.WallpaperDir);
                    var installDir = await Task.Run(() => WallpaperArchiveInstaller.InstallIntoLibrary(filePath, root, cancellation), cancellation);
                    // We do not autoSetWallpaper for .zip.
                    // Publication has committed; do not recursively delete it on
                    // UI registration failure. A later scan can recover it.
                    return AddWallpaper(installDir) ?? throw new InvalidOperationException("Wallpaper installed but library registration failed.");
                }
                finally
                {
                    semaphoreSlimInstallLock.Release();
                }
            }
            else if (FileTypes.GetFileType(filePath) is not (WallpaperType)(-1) and var fileType)
            {
                if (mediaFormatConverter.RequiresConversion(filePath, out var newExt))
                {
                    if (!await dialogService.ShowConfirmationDialogAsync($"{i18n.GetString("DescriptionConfirmFileConvertion/Text")}"))
                        return null;

                    return await MediaConversionWorkspace.RunAsync(Constants.CommonPaths.TempDir, filePath, newExt,
                        mediaFormatConverter.TryConvertAsync,
                        converted => AddLocalWallpaperAsync(converted, FileTypes.GetFileType(converted), autoSetWallpaper),
                        retainAfterHandoff: true, cleanupError: error => Logger.Error(error), cancellation: cancellation);
                }

                return await AddLocalWallpaperAsync(filePath, fileType, autoSetWallpaper);
            }
            throw new InvalidOperationException($"{i18n.GetString("TextUnsupportedFile")} ({Path.GetExtension(filePath)})");
        }

        private async Task<LibraryModel> AddLocalWallpaperAsync(string filePath, WallpaperType fileType, bool autoSetWallpaper)
        {
            var arguments = fileType.IsApplicationWallpaper() ?
                await dialogService.ShowTextInputDialogAsync(i18n.GetString("TextWallpaperCommandlineArgs"), "Examples: --myarguments1 -myargument2") :
                string.Empty;

            // Show and confirm project files.
            if (fileType.IsDirectoryProject() && !await dialogService.ShowWallpaperProjectDirectoryDialogAsync(Path.GetDirectoryName(filePath)))
                return null;

            var result = await desktopCore.CreateWallpaper(filePath, fileType, arguments);
            var model = result != null ? AddWallpaper(result) : null;

            if (autoSetWallpaper && model != null)
                await desktopCore.SetWallpaper(model, userSettings.Settings.SelectedDisplay);

            return model;
        }

        /// <summary>
        /// Bulk import wallpapers; Only supports local media files and wallpaper package format.
        /// </summary>
        public async Task AddWallpapers(List<string> files, CancellationToken cancellationToken, IProgress<int> progress)
        {
            // Bulk import only supports wallpaper package and media files.
            files.RemoveAll(x => !FileTypes.IsWallpaperPackageExtension(x) && !FileTypes.GetFileType(x).IsMediaWallpaper());
            for (int i = 0; i < files.Count; i++)
            {
                try
                {
                    if (cancellationToken.IsCancellationRequested)
                        break;

                    var file = files[i];
                    if (FileTypes.IsWallpaperPackageExtension(file))
                    {
                        await AddWallpaperFile(file, false, cancellationToken);
                    }
                    else
                    {
                        var root = StartupStoragePolicy.RequireDefaultLibrary(userSettings.Settings.WallpaperDir);
                        Task<string> InstallMedia(string source) => WallpaperMediaInstaller.InstallAsync(root,
                            stage => wallpaperLibraryFactory.CreateMediaWallpaperPackageAsync(source, stage, true),
                            cancellationToken);

                        string wallpaperDirectory;
                        if (mediaFormatConverter.RequiresConversion(file, out var newExt))
                        {
                            wallpaperDirectory = await MediaConversionWorkspace.RunAsync(Constants.CommonPaths.TempDir, file, newExt,
                                mediaFormatConverter.TryConvertAsync, InstallMedia,
                                retainAfterHandoff: false, cleanupError: error => Logger.Error(error), cancellation: cancellationToken);
                            if (wallpaperDirectory == null)
                                continue;
                        }
                        else
                        {
                            wallpaperDirectory = await InstallMedia(file);
                        }
                        // The complete package has committed. As with ZIP imports,
                        // retain it if UI registration fails; a later scan can recover it.
                        if (AddWallpaperFolder(wallpaperDirectory) == null)
                            throw new InvalidOperationException("Media wallpaper installed but library registration failed.");
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception e)
                {
                    Logger.Error(e);
                }
                progress.Report(100 * (i + 1) / files.Count);
            }
        }

        public async Task<LibraryModel> AddWallpaperLink(Uri uri, bool autoSetWallpaper) => await AddWallpaperLink(uri.OriginalString, autoSetWallpaper);

        public async Task<LibraryModel> AddWallpaperLink(string url, bool autoSetWallpaper)
        {
            var type = (userSettings.Settings.AutoDetectOnlineStreams && WebContentUtil.IsSupportedVideoStream(url)) ? WallpaperType.videostream : WallpaperType.url;
            var result = await desktopCore.CreateWallpaper(url, type);
            var model = result != null ? AddWallpaper(result) : null;

            if (autoSetWallpaper && model != null)
                await desktopCore.SetWallpaper(model, userSettings.Settings.SelectedDisplay);

            return model;
        }

        public LibraryModel AddWallpaperFolder(string folder)
        {
            return AddWallpaper(folder);
        }

        /// <summary>
        /// Rescans wallpaper directory and update library.
        /// </summary>
        public void UpdateWallpaperDirectory(string newDir)
        {
            LibraryItems.Clear();
            wallpaperScanFolders.Clear();
            wallpaperScanFolders.Add(Path.Combine(newDir, Constants.CommonPartialPaths.WallpaperInstallDir));
            wallpaperScanFolders.Add(Path.Combine(newDir, Constants.CommonPartialPaths.WallpaperInstallTempDir));
            using (LibraryItemsFiltered.DeferRefresh())
            {
                foreach (var item in ScanWallpaperFolders(wallpaperScanFolders))
                {
                    LibraryItems.Add(item);
                }
            }
        }

        public void UpdateAnimationSettings(LivelyGUIState state)
        {
            foreach (var item in LibraryItems)
                item.ImagePath = state == LivelyGUIState.lite ? item.ThumbnailPath : item.PreviewClipPath ?? item.ThumbnailPath;
        }

        #endregion //public methods

        #region helpers

        private LibraryModel AddWallpaper(string folderPath)
        {
            try
            {
                var item = wallpaperLibraryFactory.CreateFromDirectory(WallpaperMetadataPolicy.RequireManagedEntry(folderPath));
                LocalizeModel(item, userSettings.Settings.Language);
                item.ImagePath = userSettings.Settings.UIMode != LivelyGUIState.lite ? item.ImagePath : item.ThumbnailPath;
                LibraryItems.Add(item);
                return item;
            }
            catch (Exception e)
            {
                Logger.Error(e);
            }
            return null;
        }

        public void RemoveWallpaper(LibraryModel model)
        {
            LibraryItems.Remove(model);
        }

        /// <summary>
        /// Load wallpapers from the given parent folder(), only top directory is scanned.
        /// </summary>
        /// <param name="folderPaths">Parent folders to search for subdirectories.</param>
        /// <returns>Sorted(based on Title) wallpaper data.</returns>
        private IEnumerable<LibraryModel> ScanWallpaperFolders(List<string> folderPaths)
        {
            var dir = new List<string[]>();
            for (int i = 0; i < folderPaths.Count; i++)
            {
                try
                {
                    dir.Add(Directory.GetDirectories(folderPaths[i], "*", SearchOption.TopDirectoryOnly));
                }
                catch (Exception e)
                {
                    Logger.Error(e);
                }
            }

            for (int i = 0; i < dir.Count; i++)
            {
                for (int j = 0; j < dir[i].Length; j++)
                {
                    var currDir = dir[i][j];
                    LibraryModel item = null;
                    try
                    {
                        item = wallpaperLibraryFactory.CreateFromDirectory(WallpaperMetadataPolicy.RequireManagedEntry(currDir));
                        LocalizeModel(item, userSettings.Settings.Language);
                        item.ImagePath = userSettings.Settings.UIMode != LivelyGUIState.lite ? item.ImagePath : item.ThumbnailPath;
                        Logger.Info($"Loaded wallpaper: {item.FilePath}");
                    }
                    catch (Exception e)
                    {
                        Logger.Error(e);
                    }

                    if (item != null)
                    {
                        yield return item;
                    }
                }
            }
        }

        private void I18n_CultureChanged(object sender, string e)
        {
            using (LibraryItemsFiltered.DeferRefresh())
            {
                foreach (var item in LibraryItems)
                    LocalizeModel(item, userSettings.Settings.Language);
            }
        }

        private static void LocalizeModel(LibraryModel model, string langCode)
        {
            var localized = LivelyInfoUtil.GetLocalized(model.LivelyInfoLocalizationPath, langCode);
            // We are only changing the display data, keep the original LivelyInfo for restore.
            model.Title = localized?.Title ?? model.LivelyInfo.Title;
            model.Desc = localized?.Desc ?? model.LivelyInfo.Desc;
            model.Author = localized?.Author ?? model.LivelyInfo.Author;
        }

        #endregion //helpers
    }
}