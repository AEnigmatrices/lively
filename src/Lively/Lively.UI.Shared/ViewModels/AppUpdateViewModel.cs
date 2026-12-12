using CommunityToolkit.Mvvm.ComponentModel;
using Lively.Grpc.Client;

namespace Lively.UI.Shared.ViewModels
{
    public partial class AppUpdateViewModel : ObservableObject
    {
        private readonly IDesktopCoreClient desktopCore;

        public AppUpdateViewModel(IDesktopCoreClient desktopCore)
        {
            this.desktopCore = desktopCore;
        }

        public string AppVersionText => "v" + desktopCore.AssemblyVersion;
        public string UpdateStatusText => "Automatic updates are disabled in this fork.";
        public string UpdateDetailsText => "No update channel is configured. This page does not check for, download or install updates.";
    }
}
