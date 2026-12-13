using System;
using System.Net.Http;
using System.Threading.Tasks;
using Lively.Common.Services;

namespace Lively.UI.WinUI.Services
{
    // Gallery cache is retired. Do not construct a client, inspect paths,
    // download, or delete existing cache data even if explicitly instantiated.
    public class DiskCacheService : ICacheService
    {
        public DiskCacheService(IHttpClientFactory httpClientFactory, string cacheDir) { }

        public Task<string> GetFileFromCacheAsync(Uri uri, bool throwException = false) =>
            throwException
                ? Task.FromException<string>(new NotSupportedException("Gallery disk cache is disabled in this fork."))
                : Task.FromResult<string>(null);

        public void RemoveExpired() { }
    }
}
