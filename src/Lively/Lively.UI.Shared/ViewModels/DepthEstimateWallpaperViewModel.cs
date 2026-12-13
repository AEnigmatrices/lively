using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lively.Models;
using System;
using System.Threading.Tasks;

namespace Lively.UI.Shared.ViewModels
{
    // Retain the page/viewmodel type; no model discovery, download, load or
    // image generation while external assets and native dependencies are unverified.
    public partial class DepthEstimateWallpaperViewModel : ObservableObject
    {
        public LibraryModel NewWallpaper => null;
        public event EventHandler OnRequestClose;
        public string SelectedImage { get; set; }
        public bool IsModelExists => false;
        public bool IsRunning => false;
        public string ErrorText => "Depth wallpaper generation is disabled pending verified model and template assets.";

        [RelayCommand(CanExecute = nameof(CanAcquireOrRun))]
        private Task Run() => Task.FromException(new NotSupportedException(ErrorText));

        [RelayCommand(CanExecute = nameof(CanAcquireOrRun))]
        private Task DownloadModel() => Task.FromException(new NotSupportedException(ErrorText));

        private bool CanAcquireOrRun() => false;

        [RelayCommand]
        private void Cancel() => OnRequestClose?.Invoke(this, EventArgs.Empty);
    }
}
