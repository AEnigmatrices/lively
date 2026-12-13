using Lively.Common;
using Lively.Common.Helpers;
using Lively.Common.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Web.WebView2.Core;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.UI.Shared.Helpers
{
    public static class WebViewUtil
    {
        public static string DownloadUrl => "https://go.microsoft.com/fwlink/p/?LinkId=2124703";

        public static bool IsWebView2Available()
        {
            try
            {
                return !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString());
            }
            catch (Exception)
            {
                return false;
            }
        }

        // Existing callers may offer the official vendor download page, but
        // the fork never downloads or executes an unapproved bootstrapper.
        public static Task<bool> InstallWebView2(IDownloadService downloader) =>
            Task.FromResult(false);
    }
}
