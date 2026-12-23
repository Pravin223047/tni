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

        var sessionId = user.FindFirst("TniSessionId")?.Value;

        if (string.IsNullOrWhiteSpace(sessionId))

        {

            return null;

        }

        var cacheKey = $"{SessionKeyPrefix}{sessionId}";

        if (_cache.TryGetValue(cacheKey, out string? accessToken) &&
            !string.IsNullOrWhiteSpace(accessToken))
        {
            return accessToken;
        }

        // IMemoryCache is process-local and can be cleared during an app restart
        // or eviction. Fall back to the token in the protected authentication
        // ticket, rather than treating a still-authenticated user as expired.
        var ticketToken = user.FindFirst("TniAccessToken")?.Value;
        return string.IsNullOrWhiteSpace(ticketToken) ? null : ticketToken;

    }

}
 