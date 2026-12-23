using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

using TNI.Blazor.Models.Authentication;

namespace TNI.Blazor.Services.Authentication;

public sealed class AuthApiService

{

    private readonly HttpClient _httpClient;
    private readonly ILogger<AuthApiService> _logger;

    public AuthApiService(
        IHttpClientFactory factory,
        IConfiguration configuration,
        IWebHostEnvironment environment,
        ILogger<AuthApiService> logger)
    {
        _httpClient = factory.CreateClient("TNI.API");
        _logger = logger;
        var frontend = environment.IsDevelopment()
            ? "http://localhost:5205/"
            : configuration["AppSettings:FrontendBaseUrl"] ?? "https://dmcpr466-5205.inc1.devtunnels.ms/";
        _httpClient.BaseAddress = ApiBaseAddressResolver.Resolve(frontend, configuration, environment.IsDevelopment());
        _logger.LogInformation("Authentication API origin configured. ApiOrigin={ApiOrigin}",
            _httpClient.BaseAddress.GetLeftPart(UriPartial.Authority));
    }

    public async Task<ApiMessageResponse> RegisterAsync(

        RegisterRequest request,

        CancellationToken cancellationToken = default)

    {

        var response = await _httpClient.PostAsJsonAsync(

            "api/auth/register",

            request,

            cancellationToken);

        _logger.LogInformation("Registration API response. StatusCode={StatusCode} TraceId={TraceId}",
            (int)response.StatusCode, System.Diagnostics.Activity.Current?.TraceId.ToString());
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
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized &&
                TryGetErrorCode(body) == "email_unconfirmed")
            {
                throw new EmailUnconfirmedLoginException();
            }

            throw new InvalidOperationException("Invalid credentials or account is not verified.");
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

    public Task<ApiMessageResponse> ForgotPasswordAsync(EmailRequest request, CancellationToken cancellationToken = default)
        => PostRecoveryAsync("api/auth/forgot-password", request, true, cancellationToken);

    public Task<ApiMessageResponse> ResendVerificationAsync(EmailRequest request, CancellationToken cancellationToken = default)
        => PostRecoveryAsync("api/auth/resend-verification", request, true, cancellationToken);

    public Task<ApiMessageResponse> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken cancellationToken = default)
        => PostRecoveryAsync("api/auth/reset-password", request, false, cancellationToken);

    private async Task<ApiMessageResponse> PostRecoveryAsync<T>(
        string route, T request, bool enumerationSafe, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _httpClient.PostAsJsonAsync(route, request, cancellationToken);
            var correlationId = response.Headers.TryGetValues("X-Correlation-ID", out var values)
                ? values.FirstOrDefault()
                : null;
            _logger.LogInformation("Authentication API response. Route={Route} StatusCode={StatusCode} CorrelationId={CorrelationId}",
                route, (int)response.StatusCode, correlationId ?? System.Diagnostics.Activity.Current?.TraceId.ToString());
            if (!response.IsSuccessStatusCode)
            {
                if (enumerationSafe && response.StatusCode != System.Net.HttpStatusCode.TooManyRequests)
                    return GenericRecoveryResponse();
                if (enumerationSafe && response.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
                    throw new AuthenticationRateLimitedException("Too many recovery requests. Try again later.");
                throw new InvalidOperationException(await GetErrorMessageAsync(response, "The request could not be completed", cancellationToken));
            }
            return await response.Content.ReadFromJsonAsync<ApiMessageResponse>(cancellationToken: cancellationToken)
                ?? (enumerationSafe ? GenericRecoveryResponse() : throw new InvalidOperationException("Invalid reset response."));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (enumerationSafe && ex is not AuthenticationRateLimitedException)
        {
            _logger.LogError(ex, "Authentication recovery transport failed. Route={Route} ExceptionType={ExceptionType}",
                route, ex.GetType().Name);
            return GenericRecoveryResponse();
        }
    }

    private static ApiMessageResponse GenericRecoveryResponse() => new()
    {
        Message = "If an eligible account exists for that email address, instructions will be sent shortly."
    };

    private static string? TryGetErrorCode(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.TryGetProperty("code", out var code) &&
                   code.ValueKind == JsonValueKind.String
                ? code.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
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

public sealed class AuthenticationRateLimitedException(string message) : InvalidOperationException(message) { }
