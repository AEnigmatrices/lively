using Octokit;
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Lively.Common.Helpers
{
    public static class GithubUtil
    {
        /// <summary>
        /// Get latest release from github after given delay.
        /// </summary>
        public static Task<Release> GetLatestRelease(string userName, string repositoryName) =>
            Task.FromException<Release>(new NotSupportedException("Mutable release discovery is disabled in this fork."));

        public static (string fileName, string url) GetAssetUrl(Release release, string assetName)
        {
            if (release == null || string.IsNullOrEmpty(assetName))
                throw new ArgumentException("An exact release asset name is required.");
            var matches = release.Assets.Where(x => string.Equals(x.Name, assetName, StringComparison.Ordinal)).Take(2).ToArray();
            return matches.Length == 1 ? (matches[0].Name, matches[0].BrowserDownloadUrl) : (null, null);
        }

        public static Version GetVersion(Release release)
        {
            return new Version(Regex.Replace(release.TagName, "[A-Za-z ]", ""));
        }

        public static int CompareAssemblyVersion(Version version)
        {
            var appVersion = new Version(System.Reflection.Assembly.GetEntryAssembly().GetName().Version.ToString());
            return version.CompareTo(appVersion);
        }

    }
}
