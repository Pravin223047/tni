using Microsoft.Extensions.Configuration;

namespace TNI.Blazor.Services.Authentication;

public static class ApiBaseAddressResolver
{
    public static Uri Resolve(string frontendBaseUri, IConfiguration configuration, bool development)
    {
        if (!Uri.TryCreate(frontendBaseUri, UriKind.Absolute, out var frontend) ||
            (frontend.Scheme != "http" && frontend.Scheme != "https"))
            throw new InvalidOperationException("A valid frontend HTTP(S) origin is required.");

        var explicitApi = configuration["AppSettings:ApiBaseUrl"];
        if (TryHttpUri(explicitApi, out var api)) return api;

        if (configuration.GetValue<bool>("AppSettings:UseDevTunnel") &&
            TryHttpUri(configuration["AppSettings:TunnelApiBaseUrl"], out api))
            return api;

        if (!IsLoopback(frontend.Host) &&
            TryHttpUri(configuration["AppSettings:TunnelApiBaseUrl"], out api))
            return api;

        if (IsLoopback(frontend.Host))
        {
            var key = development ? "AppSettings:HttpBaseUrl" : "AppSettings:HttpsBaseUrl";
            if (TryHttpUri(configuration[key], out api))
                return new UriBuilder(api) { Host = frontend.Host }.Uri;
        }

        var labels = frontend.Host.Split('.');
        var dash = labels[0].LastIndexOf('-');
        if (dash > 0 && int.TryParse(labels[0].AsSpan(dash + 1), out var frontendPort) && frontendPort == 5205)
        {
            labels[0] = labels[0][..(dash + 1)] + "5232";
            return new UriBuilder(frontend) { Host = string.Join('.', labels), Path = "/", Query = "", Fragment = "" }.Uri;
        }

        throw new InvalidOperationException("Configure AppSettings:ApiBaseUrl or AppSettings:TunnelApiBaseUrl.");
    }

    private static bool TryHttpUri(string? value, out Uri uri)
    {
        if (Uri.TryCreate(value, UriKind.Absolute, out var candidate) &&
            (candidate.Scheme == "http" || candidate.Scheme == "https") &&
            string.IsNullOrEmpty(candidate.UserInfo))
        { uri = candidate; return true; }
        uri = null!; return false;
    }

    private static bool IsLoopback(string host) =>
        host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
        System.Net.IPAddress.TryParse(host, out var address) && System.Net.IPAddress.IsLoopback(address);
}
