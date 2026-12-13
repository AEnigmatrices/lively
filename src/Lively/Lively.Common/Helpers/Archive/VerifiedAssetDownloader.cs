using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Lively.Common.Helpers.Archive
{
    // Only trusted callers may supply the immutable expected URI, length and
    // digest. A checksum fetched from the same untrusted response is not a pin.
    // No active runtime asset acquisition is enabled by this helper.
    internal static class VerifiedAssetDownloader
    {
        internal static async Task DownloadAsync(Uri uri, string destination, long expectedLength,
            string expectedSha256, CancellationToken cancellation = default, IProgress<long> progress = null)
        {
            using (var transport = new HttpClientHandler
            {
                AllowAutoRedirect = false,
                AutomaticDecompression = DecompressionMethods.None,
                UseCookies = false
            })
            using (var client = new HttpClient(transport, false))
                await DownloadCoreAsync(client, uri, destination, expectedLength, expectedSha256, cancellation, progress)
                    .ConfigureAwait(false);
        }

        // Synthetic transport seam for contracts. Production calls the public
        // method with its redirect-disabled, non-decompressing transport.
        internal static async Task DownloadCoreAsync(HttpClient client, Uri uri, string destination,
            long expectedLength, string expectedSha256, CancellationToken cancellation, IProgress<long> progress = null)
        {
            cancellation.ThrowIfCancellationRequested();
            if (uri == null || !uri.IsAbsoluteUri || uri.Scheme != Uri.UriSchemeHttps ||
                string.IsNullOrEmpty(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo) ||
                !string.IsNullOrEmpty(uri.Fragment) || uri.Port != 443)
                throw new ArgumentException("Asset URI must be an exact HTTPS URL without credentials or fragment.", nameof(uri));
            if (expectedLength <= 0 || expectedLength > ArchiveExtractionLimits.Default.MaxArchiveBytes)
                throw new ArgumentOutOfRangeException(nameof(expectedLength));
            if (expectedSha256 == null || expectedSha256.Length != 64)
                throw new ArgumentException("Expected SHA-256 must contain 64 hexadecimal characters.", nameof(expectedSha256));
            foreach (char ch in expectedSha256)
                if (!Uri.IsHexDigit(ch))
                    throw new ArgumentException("Expected SHA-256 must contain 64 hexadecimal characters.", nameof(expectedSha256));

            var target = ArchivePathPolicy.GetRoot(destination);
            var parent = ArchivePathPolicy.GetRoot(Path.GetDirectoryName(target));
            target = ArchivePathPolicy.Resolve(parent, Path.GetFileName(target), false);
            ArchivePathPolicy.CheckDirectoryChain(parent);
            if (!Directory.Exists(parent))
                throw new DirectoryNotFoundException("Verified download destination parent does not exist.");
            ArchivePathPolicy.RequireMissing(target);

            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
            {
                timeout.CancelAfter(TimeSpan.FromMinutes(10));
                var token = timeout.Token;
                using (var request = new HttpRequestMessage(HttpMethod.Get, uri))
                using (var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false))
                {
                    response.EnsureSuccessStatusCode();
                    if (response.StatusCode != HttpStatusCode.OK)
                        throw new InvalidDataException("Only a complete HTTP 200 response is accepted.");
                    if (response.RequestMessage != null && response.RequestMessage.RequestUri != uri)
                        throw new InvalidDataException("Unexpected asset response URI.");
                    if (response.Content == null || response.Content.Headers.ContentEncoding.Count != 0 ||
                        (response.Content.Headers.ContentLength.HasValue &&
                         response.Content.Headers.ContentLength.Value != expectedLength))
                        throw new InvalidDataException("Asset response encoding or length does not match policy.");

                    token.ThrowIfCancellationRequested();
                    var pending = ArchivePathPolicy.Resolve(parent, Guid.NewGuid().ToString("N") + ".download-pending", false);
                    ArchivePathPolicy.CheckDirectoryChain(parent);
                    using (var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (var hash = SHA256.Create())
                    using (var output = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        var buffer = new byte[81920];
                        long received = 0;
                        while (true)
                        {
                            token.ThrowIfCancellationRequested();
                            int count = await input.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(false);
                            token.ThrowIfCancellationRequested();
                            if (count == 0) break;
                            if (count > expectedLength - received)
                                throw new InvalidDataException("Asset exceeds pinned length.");
                            await output.WriteAsync(buffer, 0, count, token).ConfigureAwait(false);
                            hash.TransformBlock(buffer, 0, count, buffer, 0);
                            received += count;
                            progress?.Report(received);
                        }
                        hash.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                        var actual = BitConverter.ToString(hash.Hash).Replace("-", "");
                        if (received != expectedLength || !string.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("Asset length or SHA-256 does not match its pin.");
                        token.ThrowIfCancellationRequested();
                        output.Flush(true);
                    }
                    token.ThrowIfCancellationRequested();
                    ArchivePathPolicy.CheckDirectoryChain(parent);
                    WallpaperMetadataPolicy.ResolveExternalFile(pending);
                    ArchivePathPolicy.RequireMissing(target);
                    File.Move(pending, target);
                    // No deletion fallback. Unpublished pending files remain
                    // for controlled recovery; no cancellation after commit.
                }
            }
        }
    }
}
