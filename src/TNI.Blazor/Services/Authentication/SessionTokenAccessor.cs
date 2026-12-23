using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Caching.Memory;

namespace TNI.Blazor.Services.Authentication;

public sealed class SessionTokenAccessor
{
    private const string SessionKeyPrefix = "TNI:Session:";

    private readonly AuthenticationStateProvider _authenticationStateProvider;
    private readonly IMemoryCache _cache;

    public SessionTokenAccessor(
        AuthenticationStateProvider authenticationStateProvider,
        IMemoryCache cache)
    {
        _authenticationStateProvider = authenticationStateProvider;
        _cache = cache;
    }

    public async Task<string?> GetAccessTokenAsync()
    {
        var authenticationState =
            await _authenticationStateProvider.GetAuthenticationStateAsync();
        ClaimsPrincipal user = authenticationState.User;

        if (user.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        // The protected authentication ticket is the durable fallback. Check it
        // even when the session identifier is absent or the process-local cache
        // has been cleared/recycled.
        var ticketToken = user.FindFirst("TniAccessToken")?.Value;

        var sessionId = user.FindFirst("TniSessionId")?.Value;
        if (!string.IsNullOrWhiteSpace(sessionId))
        {
            var cacheKey = $"{SessionKeyPrefix}{sessionId}";
            if (_cache.TryGetValue(cacheKey, out string? cachedToken) &&
                !string.IsNullOrWhiteSpace(cachedToken))
            {
                return cachedToken;
            }
        }

        return string.IsNullOrWhiteSpace(ticketToken) ? null : ticketToken;
    }
}
