using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

using TNI.Blazor.Models.Authentication;

namespace TNI.Blazor.Services.Authentication;

public sealed class AuthApiService

{

    private readonly HttpClient _httpClient;

    public AuthApiService(
        IHttpClientFactory factory,
        IConfiguration configuration,
        IWebHostEnvironment environment)

    {

        _httpClient = factory.CreateClient("TNI.API");

        var settingName = environment.IsDevelopment()
            ? "AppSettings:HttpBaseUrl"
            : "AppSettings:HttpsBaseUrl";
        var expectedScheme = environment.IsDevelopment()
            ? Uri.UriSchemeHttp
            : Uri.UriSchemeHttps;
        var baseUrl = configuration[settingName];

        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseAddress) ||
            baseAddress.Scheme != expectedScheme)
        {
            throw new InvalidOperationException(
                $"A valid {expectedScheme} API base URL is required in {settingName}.");
        }

        _httpClient.BaseAddress = baseAddress;

    }

    public async Task<ApiMessageResponse> RegisterAsync(

        RegisterRequest request,

        CancellationToken cancellationToken = default)

    {

        var response = await _httpClient.PostAsJsonAsync(

            "api/auth/register",

            request,

            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                await GetErrorMessageAsync(
                    response,
                    "Registration failed",
                    cancellationToken));
        }

        return await response.Content

            .ReadFromJsonAsync<ApiMessageResponse>(

                cancellationToken: cancellationToken)

            ?? throw new InvalidOperationException(

                "Invalid registration response.");

    }

    public async Task<AuthResponse> LoginAsync(

        LoginRequest request,

        CancellationToken cancellationToken = default)

    {

        var response = await _httpClient.PostAsJsonAsync(

            "api/auth/login",

            request,

            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                await GetErrorMessageAsync(
                    response,
                    "Login failed",
                    cancellationToken));
        }

        return await response.Content

            .ReadFromJsonAsync<AuthResponse>(

                cancellationToken: cancellationToken)

            ?? throw new InvalidOperationException(

                "Invalid login response.");

    }

    public async Task<ApiMessageResponse> ConfirmEmailAsync(

        ConfirmEmailRequest request,

        CancellationToken cancellationToken = default)

    {

        var response = await _httpClient.PostAsJsonAsync(

            "api/auth/confirm-email",

            request,

            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                await GetErrorMessageAsync(
                    response,
                    "Email confirmation failed",
                    cancellationToken));
        }

        var result = await response.Content
            .ReadFromJsonAsync<ApiMessageResponse>(
                cancellationToken: cancellationToken);
        return result ?? new ApiMessageResponse

        {

            Message = "Email confirmed successfully."

        };

    }

    private static async Task<string> GetErrorMessageAsync(
        HttpResponseMessage response,
        string fallback,
        CancellationToken cancellationToken)
    {
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!string.IsNullOrWhiteSpace(body))
        {
            try
            {
                using var document = JsonDocument.Parse(body);
                if (document.RootElement.ValueKind == JsonValueKind.Object)
                {
                    foreach (var property in document.RootElement.EnumerateObject())
                    {
                        if ((property.Name.Equals("message", StringComparison.OrdinalIgnoreCase) ||
                             property.Name.Equals("detail", StringComparison.OrdinalIgnoreCase) ||
                             property.Name.Equals("title", StringComparison.OrdinalIgnoreCase)) &&
                            property.Value.ValueKind == JsonValueKind.String &&
                            !string.IsNullOrWhiteSpace(property.Value.GetString()))
                        {
                            return property.Value.GetString()!;
                        }
                    }
                }
            }
            catch (JsonException)
            {
                // Non-JSON error bodies, such as a development exception page, use the fallback.
            }
        }

        return $"{fallback} (HTTP {(int)response.StatusCode}).";
    }

}
 