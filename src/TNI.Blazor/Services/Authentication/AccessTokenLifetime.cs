using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;

namespace TNI.Blazor.Services.Authentication;

public static class AccessTokenLifetime
{
    public static DateTimeOffset? GetExpiryUtc(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        try
        {
            var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
            return jwt.ValidTo == DateTime.MinValue ? null : new DateTimeOffset(DateTime.SpecifyKind(jwt.ValidTo, DateTimeKind.Utc));
        }
        catch (ArgumentException) { return null; }
        catch (SecurityTokenException) { return null; }
    }

    public static TimeSpan GetRemainingLifetime(string token, DateTimeOffset? now = null)
    {
        var expiry = GetExpiryUtc(token);
        return expiry is null ? TimeSpan.Zero : expiry.Value - (now ?? DateTimeOffset.UtcNow);
    }
}
