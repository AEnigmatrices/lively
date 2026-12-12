using Lively.Models.Services;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Grpc.Client
{
    // No connection or background subscription is needed for a disabled service.
    public class AppUpdaterClient : IAppUpdaterClient
    {
        public AppUpdateStatus Status => AppUpdateStatus.notchecked;
        public DateTime LastCheckTime => DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc);
        public Version LastCheckVersion => null;
        public string LastCheckChangelog => null;
        public Uri LastCheckUri => null;
        public string LastCheckFileName => null;
        public event EventHandler<AppUpdaterEventArgs> UpdateChecked { add { } remove { } }

        public Task CheckUpdate() => Task.FromException(Disabled());
        public Task<(Uri Url, string FileName, Version AppVersion)> GetLatestRelease(bool isBeta) =>
            Task.FromException<(Uri, string, Version)>(Disabled());
        public Task StartUpdate() => Task.FromException(Disabled());
        public Task SwitchReleaseChannel(bool isBeta, CancellationToken ct) => Task.FromException(Disabled());
        public void Dispose() { }

        private static NotSupportedException Disabled() =>
            new NotSupportedException("Application updates are disabled in this fork.");
    }
}
