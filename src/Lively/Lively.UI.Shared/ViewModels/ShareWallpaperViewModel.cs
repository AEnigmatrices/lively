using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lively.Common;
using Lively.Common.Helpers.Files;
using Lively.Common.Services;
using Lively.Gallery.Client;
using Lively.Models;
using Lively.UI.WinUI.Extensions;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Windows.Storage.Pickers;

namespace Lively.UI.Shared.ViewModels
{
    public partial class ShareWallpaperViewModel : ObservableObject
    {
        private readonly GalleryClient galleryClient;
        private readonly LibraryViewModel libraryVm;
        private readonly IFileService fileService;

        public ShareWallpaperViewModel(GalleryClient galleryClient,
            LibraryViewModel libraryVm,
            IFileService fileService)
        {
            this.galleryClient = galleryClient;
            this.libraryVm = libraryVm;
            this.fileService = fileService;

        }

        [ObservableProperty]
        private LibraryModel model;

        [ObservableProperty]
        private string exportStatus;

        private bool canExportFile = true;
        private RelayCommand _exportFileCommand;
        public RelayCommand ExportFileCommand =>
            _exportFileCommand ??= new RelayCommand(async () => await ExportFile(), () => canExportFile);

        private bool canUploadFile = false;
        private RelayCommand _galleryFileUploadCommand;
        public RelayCommand GalleryFileUploadCommand =>
            _galleryFileUploadCommand ??= new RelayCommand(async () => await UploadFile(), () => canUploadFile);

        private bool canCopyLink = false;
        private RelayCommand _copyLinkCommand;
        public RelayCommand CopyLinkCommand =>
           _copyLinkCommand ??= new RelayCommand(async () => await CopyLink(), () => canCopyLink);

        private async Task ExportFile()
        {
            try
            {
                canExportFile = false;
                ExportFileCommand.NotifyCanExecuteChanged();

                ExportStatus = string.Empty;
                // FileSavePicker can pre-create a target. The native picker
                // returns a path; export itself exclusively publishes a new file.
                var file = FileDialogNative.PickSaveFile("Compressed archive\0*.zip\0\0", Model.Title, "zip");
                if (file != null)
                {
                    await libraryVm.WallpaperExport(Model, file);
                    ExportStatus = "Export completed.";
                    FileUtil.OpenFolder(file);
                }
            }
            catch (Exception ex)
            {
                ExportStatus = "Export failed. Choose a new ZIP filename outside the source folder. " + ex.Message;
            }
            finally
            {
                canExportFile = true;
                ExportFileCommand.NotifyCanExecuteChanged();
            }
        }

        private Task UploadFile() =>
            Task.FromException(new NotSupportedException("Gallery is disabled in this fork."));

        private async Task CopyLink()
        {
            //TODO
        }
    }
}
