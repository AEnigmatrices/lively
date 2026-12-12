using Lively.Gallery.Client;
using Lively.Gallery.Client.Interfaces;
using Lively.Models.Gallery.API;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class DisabledGalleryTests
{
    private sealed class NoHttp : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => throw new InvalidOperationException("Unexpected transport creation.");
    }

    private sealed class NoTokens : ITokenStore
    {
        public TokensModel Get() => throw new InvalidOperationException("Unexpected token read.");
        public void Set(string accessToken, string refreshToken, string provider, DateTime expiration) =>
            throw new InvalidOperationException("Unexpected token write.");
        public void Clear() => throw new InvalidOperationException("Unexpected token clear.");
    }

    private static GalleryClient Create() =>
        new(new NoHttp(), "https://example.invalid/", "https://example.invalid/google",
            "https://example.invalid/github", new NoTokens());

    [TestMethod]
    public async Task InitializationIsInertWithoutTransportOrTokenAccess()
    {
        var gallery = Create();
        int events = 0;
        gallery.LoggedIn += (_, _) => events++;
        gallery.LoggedOut += (_, _) => events++;
        await gallery.InitializeAsync();
        Assert.IsFalse(gallery.IsLoggedIn);
        Assert.IsNull(gallery.CurrentUser);
        Assert.IsNull(gallery.Tokens.AccessToken);
        Assert.IsNull(gallery.Tokens.RefreshToken);
        Assert.AreEqual(string.Empty, gallery.Host);
        Assert.AreEqual(0, events);
    }

    [TestMethod]
    [DataRow("GOOGLE")]
    [DataRow("GITHUB")]
    public async Task OAuthCodeRequestIsRejected(string provider)
    {
        await Assert.ThrowsExactlyAsync<NotSupportedException>(() => Create().RequestCodeAsync(provider));
    }

    [TestMethod]
    public async Task AuthenticationAndAccountActionsAreRejected()
    {
        var gallery = Create();
        await Assert.ThrowsExactlyAsync<NotSupportedException>(() => gallery.AuthenticateGoogleAsync("synthetic"));
        await Assert.ThrowsExactlyAsync<NotSupportedException>(() => gallery.AuthenticateGithubAsync("synthetic"));
        await Assert.ThrowsExactlyAsync<NotSupportedException>(() => gallery.GetMeAsync());
        await Assert.ThrowsExactlyAsync<NotSupportedException>(() => gallery.LogoutAsync());
        await Assert.ThrowsExactlyAsync<NotSupportedException>(() => gallery.DeleteAccountAsync());
        Assert.IsFalse(gallery.IsLoggedIn);
    }

    [TestMethod]
    public async Task GalleryQueriesAndSubscriptionsAreRejected()
    {
        var gallery = Create();
        int events = 0;
        gallery.WallpaperSubscribed += (_, _) => events++;
        gallery.WallpaperUnsubscribed += (_, _) => events++;
        await Assert.ThrowsExactlyAsync<NotSupportedException>(() => gallery.GetBackendHealthAsync());
        await Assert.ThrowsExactlyAsync<NotSupportedException>(() => gallery.SearchWallpapers(null!));
        await Assert.ThrowsExactlyAsync<NotSupportedException>(() => gallery.GetWallpaperInfoAsync("synthetic"));
        await Assert.ThrowsExactlyAsync<NotSupportedException>(() => gallery.GetWallpaperSubscriptions());
        await Assert.ThrowsExactlyAsync<NotSupportedException>(() => gallery.SubscribeToWallpaperAsync("synthetic"));
        await Assert.ThrowsExactlyAsync<NotSupportedException>(() => gallery.UnsubscribeFromWallpaperAsync("synthetic"));
        Assert.AreEqual(0, events);
    }

    [TestMethod]
    public async Task DownloadDoesNotCreateOrOverwriteFiles()
    {
        var parent = Directory.CreateTempSubdirectory("fork-gallery-");
        try
        {
            var gallery = Create();
            var target = Path.Combine(parent.FullName, "existing.zip");
            var missing = Path.Combine(parent.FullName, "missing.zip");
            File.WriteAllText(target, "unchanged");
            int callbacks = 0;
            await Assert.ThrowsExactlyAsync<NotSupportedException>(() =>
                gallery.DownloadWallpaperAsync("synthetic", target, CancellationToken.None, (_, _, _) => callbacks++));
            await Assert.ThrowsExactlyAsync<NotSupportedException>(() =>
                gallery.DownloadWallpaperAsync("synthetic", missing, CancellationToken.None));
            Assert.AreEqual("unchanged", File.ReadAllText(target));
            Assert.IsFalse(File.Exists(missing));
            Assert.AreEqual(0, callbacks);
        }
        finally { parent.Delete(true); }
    }

    [TestMethod]
    public void HistoricalTokenStoreNeverRetainsCredentials()
    {
        var store = new JsonTokenStore();
        var first = store.Get();
        first.AccessToken = "synthetic";
        Assert.IsNull(store.Get().AccessToken);
        Assert.IsNull(store.Get().RefreshToken);
    }

    [TestMethod]
    public void HistoricalTokenStoreRejectsWritesAndClears()
    {
        var store = new JsonTokenStore();
        Assert.ThrowsExactly<NotSupportedException>(() =>
            store.Set("synthetic", "synthetic", "test", DateTime.UtcNow));
        Assert.ThrowsExactly<NotSupportedException>(() => store.Clear());
        Assert.IsNull(store.Get().AccessToken);
    }

    [TestMethod]
    public async Task UploadDoesNotReadOrCloseCallerStream()
    {
        var parent = Directory.CreateTempSubdirectory("fork-gallery-upload-");
        try
        {
            var target = Path.Combine(parent.FullName, "synthetic.zip");
            File.WriteAllText(target, "synthetic");
            using var stream = File.OpenRead(target);
            await Assert.ThrowsExactlyAsync<NotSupportedException>(() => Create().UploadWallpaperAsync(stream));
            Assert.IsTrue(stream.CanRead);
            Assert.AreEqual(0L, stream.Position);
        }
        finally { parent.Delete(true); }
    }
}
