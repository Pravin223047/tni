namespace TNI.API.Infrastructure;

public static class AuthenticationFrontendOriginResolver
{
    public static string Resolve(HttpRequest request, IConfiguration configuration)
    {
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
        var configured = configuration["Verification:BaseUrl"];
        if (Uri.TryCreate(configured, UriKind.Absolute, out var uri) &&
            (uri.Scheme == "http" || uri.Scheme == "https") &&
            !string.IsNullOrWhiteSpace(uri.Host) && string.IsNullOrEmpty(uri.UserInfo))
            return uri.ToString().TrimEnd('/');

        throw new InvalidOperationException("Frontend origin is not configured for this API host.");
    }
}
