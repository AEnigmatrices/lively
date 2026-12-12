using Lively.Gallery.Client.Interfaces;
using Lively.Models.Gallery.API;

namespace Lively.Gallery.Client
{
    // The initial fork has no Gallery backend. Preserve the public API shape
    // without constructing a transport, reading tokens or opening a listener.
    public class GalleryClient
    {
        public GalleryClient() { }

        // Compatibility overload: dependencies are deliberately never accessed.
        public GalleryClient(IHttpClientFactory httpClientFactory, string host, string authLink,
            string githubAuthLink, ITokenStore tokenStore) { }

        public string Host => string.Empty;
        public ProfileDto CurrentUser
        {
            get => null!;
            set
            {
                if (value != null)
                    throw Disabled();
            }
        }
        public TokensModel Tokens => new();
        public bool IsLoggedIn => false;
        public event EventHandler<object> LoggedIn { add { } remove { } }
        public event EventHandler<object> LoggedOut { add { } remove { } }
        public event EventHandler<string> WallpaperUnsubscribed { add { } remove { } }
        public event EventHandler<string> WallpaperSubscribed { add { } remove { } }

        public Task InitializeAsync() => Task.CompletedTask;
        public Task<ProfileDto> GetMeAsync() => Reject<ProfileDto>();
        public Task<string?> DeleteAccountAsync() => Reject<string?>();
        public Task<string> RequestCodeAsync(string provider) => Reject<string>();
        public Task<TokensModel> AuthenticateGoogleAsync(string googleCode) => Reject<TokensModel>();
        public Task<TokensModel> AuthenticateGithubAsync(string githubCode) => Reject<TokensModel>();
        public Task<bool> LogoutAsync() => Reject<bool>();
        public Task DownloadWallpaperAsync(string id, string fileName, CancellationToken ct,
            Action<float, float, float> progressCallback = null!) => Task.FromException(Disabled());
        public Task<WallpaperDto> UploadWallpaperAsync(FileStream stream) => Reject<WallpaperDto>();
        public Task<WallpaperDto> GetWallpaperInfoAsync(string id) => Reject<WallpaperDto>();
        public Task<Page<WallpaperDto>> SearchWallpapers(SearchQuery searchQuery) => Reject<Page<WallpaperDto>>();
        public Task<List<WallpaperDto>> GetWallpaperSubscriptions() => Reject<List<WallpaperDto>>();
        public Task<bool> SubscribeToWallpaperAsync(string id) => Reject<bool>();
        public Task<bool> UnsubscribeFromWallpaperAsync(string id) => Reject<bool>();
        public Task<HealthResult> GetBackendHealthAsync() => Reject<HealthResult>();

        private static Task<T> Reject<T>() => Task.FromException<T>(Disabled());
        private static NotSupportedException Disabled() =>
            new NotSupportedException("Gallery is disabled in this fork.");
    }
}
