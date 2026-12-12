using Lively.Gallery.Client.Interfaces;
using Lively.Models.Gallery.API;

namespace Lively.Gallery.Client
{
    // Retained for source compatibility only. Disabled Gallery must not
    // read, write or clear any stored credentials, even through this helper.
    public class JsonTokenStore : ITokenStore
    {
        public TokensModel Get() => new();

        public void Set(string accessToken, string refreshToken, string provider, DateTime expiration) =>
            throw new NotSupportedException("Gallery token storage is disabled in this fork.");

        public void Clear() =>
            throw new NotSupportedException("Gallery token storage is disabled in this fork.");
    }
}
