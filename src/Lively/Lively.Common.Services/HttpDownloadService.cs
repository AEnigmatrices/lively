using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Common.Services
{
    // Historical interface lacks a trusted digest and exact expected length.
    // Keep its contract compilable, but never acquire unverified assets.
    public class HttpDownloadService : IDownloadService
    {
        public HttpDownloadService(IHttpClientFactory httpClientFactory) { }

        public Task DownloadFile(Uri url, string filePath, IProgress<(double downloaded, double total)> progress, CancellationToken cancellationToken) =>
            cancellationToken.IsCancellationRequested ? Task.FromCanceled(cancellationToken) :
            Task.FromException(new NotSupportedException("Unverified asset downloads are disabled in this fork."));

        public Task DownloadFile(Uri url, string filePath) =>
            DownloadFile(url, filePath, null, CancellationToken.None);
    }
}
