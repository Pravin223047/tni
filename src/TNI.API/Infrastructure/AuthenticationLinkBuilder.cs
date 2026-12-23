namespace TNI.API.Infrastructure;

public static class AuthenticationLinkBuilder
{
    public static string Build(string baseUrl, string path, Guid userId, string token)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var origin) ||
            (origin.Scheme != "http" && origin.Scheme != "https") ||
            !string.IsNullOrEmpty(origin.UserInfo) || !path.StartsWith('/'))
            throw new InvalidOperationException("Authentication link origin is invalid.");
        return $"{origin.ToString().TrimEnd('/')}{path}?userId={Uri.EscapeDataString(userId.ToString())}&token={Uri.EscapeDataString(token)}";
    }
}
