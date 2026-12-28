namespace TNI.API.Infrastructure;

public static class AuthenticationFrontendOriginResolver
{
    public static string Resolve(HttpRequest request, IConfiguration configuration)
    {
        // Explicit public base URL wins (production/tunnel), never hard-coded.
        var publicBase = configuration["App:PublicBaseUrl"] ?? configuration["Verification:BaseUrl"];
        if (TryGetTrustedOrigin(publicBase, out var publicOrigin))
            return publicOrigin;

        var host = request.Host.Host;
        var scheme = request.IsHttps ? "https" : "http";
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
            System.Net.IPAddress.TryParse(host, out var address) && System.Net.IPAddress.IsLoopback(address))
            return new UriBuilder(scheme, host, request.Host.Port == 7290 ? 7147 : 5205).Uri.ToString().TrimEnd('/');

        var labels = host.Split('.');
        var dash = labels[0].LastIndexOf('-');
        if (dash > 0 && int.TryParse(labels[0].AsSpan(dash + 1), out var port) && port == 5232)
        {
            labels[0] = labels[0][..(dash + 1)] + "5205";
            return $"{scheme}://{string.Join('.', labels)}";
        }
        // A fixed configured origin is the trusted fallback for Swagger, reverse proxies,
        // and custom Dev Tunnel hostnames where the API host cannot be mapped safely.
        var configured = configuration["Verification:BaseUrl"];
        if (TryGetTrustedOrigin(configured, out var configuredOrigin))
            return configuredOrigin;

        // Fall back only to an explicitly configured CORS origin; never reflect an
        // arbitrary Host or Origin header into an authentication link.
        var allowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        var preferred = allowedOrigins.FirstOrDefault(value =>
            Uri.TryCreate(value, UriKind.Absolute, out var allowed) &&
            allowed.Host.Contains("devtunnels.ms", StringComparison.OrdinalIgnoreCase))
            ?? allowedOrigins.FirstOrDefault(value =>
                Uri.TryCreate(value, UriKind.Absolute, out var allowed) &&
                allowed.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase));
        if (TryGetTrustedOrigin(preferred, out var allowedOrigin))
            return allowedOrigin;

        throw new InvalidOperationException(
            "Frontend origin is not configured. Set Verification:BaseUrl or a trusted Cors:AllowedOrigins entry.");
    }

    private static bool TryGetTrustedOrigin(string? value, out string origin)
    {
        origin = string.Empty;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            string.IsNullOrWhiteSpace(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            return false;
        origin = uri.ToString().TrimEnd('/');
        return true;
    }
}
