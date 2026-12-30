using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using TNI.Blazor.Models.Admin;
using TNI.Blazor.Services.Authentication;

namespace TNI.Blazor.Services.Admin;

/// <summary>Reads safe Admin-managed settings for employee-facing pages.</summary>
public sealed class PublicSettingsService
{
    private readonly HttpClient _httpClient;
    private IReadOnlyDictionary<string, string>? _cache;

    public PublicSettingsService(IHttpClientFactory factory, IConfiguration configuration, IWebHostEnvironment environment)
    {
        _httpClient = factory.CreateClient("TNI.API");
        var frontend = environment.IsDevelopment()
            ? "http://localhost:5205/"
            : configuration["AppSettings:FrontendBaseUrl"] ?? "https://dmcpr466-5205.inc1.devtunnels.ms/";
        _httpClient.BaseAddress = ApiBaseAddressResolver.Resolve(frontend, configuration, environment.IsDevelopment());
    }

    public async Task<IReadOnlyDictionary<string, string>> GetAsync(CancellationToken ct = default)
    {
        // Branding/settings must reflect Admin saves without an app restart.
        _cache = null;
        try
        {
            var rows = await _httpClient.GetFromJsonAsync<List<AdminSettingRow>>("api/settings/public", ct) ?? [];
            _cache = rows.ToDictionary(x => x.Key, x => x.Value ?? "", StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            _cache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
        return _cache;
    }
}
