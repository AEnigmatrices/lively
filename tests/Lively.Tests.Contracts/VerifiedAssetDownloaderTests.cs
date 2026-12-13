using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using Lively.Common.Helpers.Archive;
using Lively.Common.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class VerifiedAssetDownloaderTests
{
    private static readonly Uri Url = new("https://example.invalid/model.zip");
    private static readonly byte[] Payload = Encoding.UTF8.GetBytes("synthetic asset");
    private static readonly string Digest = Convert.ToHexString(SHA256.HashData(Payload));

    private sealed class Transport : HttpMessageHandler
    {
        private readonly Func<HttpResponseMessage> response;
        public int Calls { get; private set; }
        public Transport(Func<HttpResponseMessage> response) => this.response = response;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            var result = response();
            result.RequestMessage = request;
            return Task.FromResult(result);
        }
    }

    private sealed class ImmediateProgress : IProgress<long>
    {
        private readonly Action action;
        public ImmediateProgress(Action action) => this.action = action;
        public void Report(long value) => action();
    }

    private sealed class NoFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => throw new InvalidOperationException("No network allowed.");
    }

    private static async Task InTemp(Func<string, Task> action)
    {
        var parent = Directory.CreateTempSubdirectory("verified-asset-");
        try { await action(Path.Combine(parent.FullName, "asset.zip")); }
        finally { parent.Delete(true); }
    }

    private static HttpResponseMessage Response(HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new ByteArrayContent(Payload) };

    [TestMethod]
    public async Task ExactAssetIsPublished()
    {
        await InTemp(async target =>
        {
            using var transport = new Transport(() => Response());
            using var client = new HttpClient(transport);
            await VerifiedAssetDownloader.DownloadCoreAsync(client, Url, target, Payload.Length, Digest, CancellationToken.None);
            CollectionAssert.AreEqual(Payload, File.ReadAllBytes(target));
            Assert.AreEqual(1, transport.Calls);
            Assert.AreEqual(0, Directory.GetFiles(Path.GetDirectoryName(target)!, "*.download-pending").Length);
        });
    }

    [TestMethod]
    [DataRow(404)]
    [DataRow(302)]
    [DataRow(206)]
    public async Task NonCompleteHttpResponseIsRejected(int status)
    {
        await InTemp(async target =>
        {
            using var transport = new Transport(() => Response((HttpStatusCode)status));
            using var client = new HttpClient(transport);
            if (status == 206)
                await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
                    VerifiedAssetDownloader.DownloadCoreAsync(client, Url, target, Payload.Length, Digest, CancellationToken.None));
            else
                await Assert.ThrowsExactlyAsync<HttpRequestException>(() =>
                    VerifiedAssetDownloader.DownloadCoreAsync(client, Url, target, Payload.Length, Digest, CancellationToken.None));
            Assert.IsFalse(File.Exists(target));
            Assert.AreEqual(0, Directory.GetFileSystemEntries(Path.GetDirectoryName(target)!).Length);
        });
    }

    [TestMethod]
    public async Task WrongDigestDoesNotPublish()
    {
        await InTemp(async target =>
        {
            using var client = new HttpClient(new Transport(() => Response()));
            await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
                VerifiedAssetDownloader.DownloadCoreAsync(client, Url, target, Payload.Length, new string('0', 64), CancellationToken.None));
            Assert.IsFalse(File.Exists(target));
        });
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(1)]
    public async Task FalseDeclaredLengthCannotBypassActualLengthCheck(int delta)
    {
        await InTemp(async target =>
        {
            var expected = Payload.Length + delta;
            using var client = new HttpClient(new Transport(() =>
            {
                var response = Response();
                response.Content.Headers.ContentLength = expected;
                return response;
            }));
            await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
                VerifiedAssetDownloader.DownloadCoreAsync(client, Url, target, expected, Digest, CancellationToken.None));
            Assert.IsFalse(File.Exists(target));
        });
    }

    [TestMethod]
    public async Task ExistingDestinationIsPreservedWithoutNetwork()
    {
        await InTemp(async target =>
        {
            File.WriteAllText(target, "preserved");
            using var transport = new Transport(() => Response());
            using var client = new HttpClient(transport);
            await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
                VerifiedAssetDownloader.DownloadCoreAsync(client, Url, target, Payload.Length, Digest, CancellationToken.None));
            Assert.AreEqual(0, transport.Calls);
            Assert.AreEqual("preserved", File.ReadAllText(target));
        });
    }

    [TestMethod]
    public async Task PreCancellationPropagatesWithoutNetwork()
    {
        await InTemp(async target =>
        {
            using var transport = new Transport(() => Response());
            using var client = new HttpClient(transport);
            using var cancel = new CancellationTokenSource();
            cancel.Cancel();
            await Assert.ThrowsExactlyAsync<OperationCanceledException>(() =>
                VerifiedAssetDownloader.DownloadCoreAsync(client, Url, target, Payload.Length, Digest, cancel.Token));
            Assert.AreEqual(0, transport.Calls);
            Assert.IsFalse(File.Exists(target));
        });
    }

    [TestMethod]
    public async Task StreamingCancellationDoesNotPublish()
    {
        await InTemp(async target =>
        {
            using var client = new HttpClient(new Transport(() => Response()));
            using var cancel = new CancellationTokenSource();
            await Assert.ThrowsExactlyAsync<OperationCanceledException>(() =>
                VerifiedAssetDownloader.DownloadCoreAsync(client, Url, target, Payload.Length, Digest, cancel.Token,
                    new ImmediateProgress(cancel.Cancel)));
            Assert.IsFalse(File.Exists(target));
        });
    }

    [TestMethod]
    [DataRow("http://example.invalid/model.zip")]
    [DataRow("https://user:password@example.invalid/model.zip")]
    public async Task UnsafeUriRejectedBeforeRequest(string address)
    {
        await InTemp(async target =>
        {
            using var transport = new Transport(() => Response());
            using var client = new HttpClient(transport);
            await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
                VerifiedAssetDownloader.DownloadCoreAsync(client, new Uri(address), target, Payload.Length, Digest, CancellationToken.None));
            Assert.AreEqual(0, transport.Calls);
            Assert.IsFalse(File.Exists(target));
        });
    }

    [TestMethod]
    public async Task MissingPinRejectedBeforeRequest()
    {
        await InTemp(async target =>
        {
            using var transport = new Transport(() => Response());
            using var client = new HttpClient(transport);
            await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
                VerifiedAssetDownloader.DownloadCoreAsync(client, Url, target, Payload.Length, "", CancellationToken.None));
            Assert.AreEqual(0, transport.Calls);
        });
    }

    [TestMethod]
    public async Task LegacyDownloadInterfaceRejectsWithoutTouchingFile()
    {
        await InTemp(async target =>
        {
            File.WriteAllText(target, "preserved");
            var service = new HttpDownloadService(new NoFactory());
            await Assert.ThrowsExactlyAsync<NotSupportedException>(() => service.DownloadFile(Url, target));
            await Assert.ThrowsExactlyAsync<NotSupportedException>(() => service.DownloadFile(Url, target, null, CancellationToken.None));
            Assert.AreEqual("preserved", File.ReadAllText(target));
        });
    }

    [TestMethod]
    public async Task MutableReleaseDiscoveryIsDisabled()
    {
        await Assert.ThrowsExactlyAsync<NotSupportedException>(() =>
            Lively.Common.Helpers.GithubUtil.GetLatestRelease("synthetic", "synthetic"));
    }

    [TestMethod]
    public void UnverifiedBundleExtractionDoesNotTouchSourceOrDestination()
    {
        var parent = Directory.CreateTempSubdirectory("disabled-bundle-");
        try
        {
            var source = parent.CreateSubdirectory("source").FullName;
            var dest = parent.CreateSubdirectory("destination").FullName;
            File.WriteAllText(Path.Combine(dest, "marker.txt"), "preserved");
            File.WriteAllText(Path.Combine(source, "1.zip"), "synthetic");
            Assert.ThrowsExactly<NotSupportedException>(() => ZipExtract.ExtractAssetBundle(0, source, dest));
            Assert.AreEqual("preserved", File.ReadAllText(Path.Combine(dest, "marker.txt")));
            Assert.AreEqual(1, Directory.GetFileSystemEntries(dest).Length);
            Assert.AreEqual("synthetic", File.ReadAllText(Path.Combine(source, "1.zip")));
        }
        finally { parent.Delete(true); }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task UnexpectedEncodingOrDeclaredLengthRejectsBeforePendingFile(bool encoding)
    {
        await InTemp(async target =>
        {
            using var client = new HttpClient(new Transport(() =>
            {
                var response = Response();
                if (encoding) response.Content.Headers.ContentEncoding.Add("gzip");
                else response.Content.Headers.ContentLength = Payload.Length + 1;
                return response;
            }));
            await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
                VerifiedAssetDownloader.DownloadCoreAsync(client, Url, target, Payload.Length, Digest, CancellationToken.None));
            Assert.AreEqual(0, Directory.GetFileSystemEntries(Path.GetDirectoryName(target)!).Length);
        });
    }

    [TestMethod]
    public async Task RedirectedDownloadParentIsRejectedBeforeNetwork()
    {
        await InTemp(async target =>
        {
            var root = Path.GetDirectoryName(target)!;
            var outside = Directory.CreateDirectory(Path.Combine(root, "outside")).FullName;
            var link = Path.Combine(root, "redirected");
            Directory.CreateSymbolicLink(link, outside);
            try
            {
                using var transport = new Transport(() => Response());
                using var client = new HttpClient(transport);
                await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
                    VerifiedAssetDownloader.DownloadCoreAsync(client, Url, Path.Combine(link, "asset.zip"),
                        Payload.Length, Digest, CancellationToken.None));
                Assert.AreEqual(0, transport.Calls);
                Assert.AreEqual(0, Directory.GetFileSystemEntries(outside).Length);
            }
            finally { Directory.Delete(link); }
        });
    }
}
