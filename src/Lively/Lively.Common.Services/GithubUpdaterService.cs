using Lively.Models.Services;
using System;
using System.Threading.Tasks;

namespace Lively.Common.Services
{
    // Historical type name retained for source compatibility. The fork has
    // no configured update channel and never queries upstream releases.
    public sealed class GithubUpdaterService : IAppUpdaterService
    {
        public AppUpdateStatus Status => AppUpdateStatus.notchecked;
        public DateTime LastCheckTime => DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc);
        public Version LastCheckVersion => null;
        public string LastCheckChangelog => null;
        public Uri LastCheckUri => null;
        public string LastCheckFileName => null;
        public event EventHandler<AppUpdaterEventArgs> UpdateChecked { add { } remove { } }

        public void Start() { }
        public void Stop() { }

        public Task<AppUpdateStatus> CheckUpdate(int fetchDelay) =>
            Task.FromException<AppUpdateStatus>(Disabled());

        public Task<(Uri Url, string FileName, Version AppVersion)> GetLatestRelease(bool isBeta) =>
            Task.FromException<(Uri, string, Version)>(Disabled());

        private static NotSupportedException Disabled() =>
            new NotSupportedException("Application updates are disabled in this fork.");
    }
}
