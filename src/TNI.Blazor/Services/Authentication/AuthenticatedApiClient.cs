using System.Net;

using System.Net.Http.Headers;

using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;

namespace TNI.Blazor.Services.Authentication;

public sealed class AuthenticatedApiClient

{

    private readonly HttpClient _httpClient;

    private readonly SessionTokenAccessor _sessionTokenAccessor;
    private readonly NavigationManager _navigation;
    private readonly ILogger<AuthenticatedApiClient> _logger;
    private bool _sessionExpiryRedirected;

    public AuthenticatedApiClient(
        HttpClient httpClient,
        SessionTokenAccessor sessionTokenAccessor,
        NavigationManager navigation,
        ILogger<AuthenticatedApiClient> logger)
    {
        _httpClient = httpClient;
        _sessionTokenAccessor = sessionTokenAccessor;
        _navigation = navigation;
        _logger = logger;
    }

    public async Task<TResponse?> GetAsync<TResponse>(

        string requestUri,

        CancellationToken cancellationToken = default)

    {

        using var request = new HttpRequestMessage(

            HttpMethod.Get,

            requestUri);

        return await SendAsync<TResponse>(

            request,

            cancellationToken);

    }

    public async Task<TResponse?> PostAsync<TRequest, TResponse>(

        string requestUri,

        TRequest requestBody,

        CancellationToken cancellationToken = default)

    {

        using var request = new HttpRequestMessage(

            HttpMethod.Post,

            requestUri)

        {

            Content = JsonContent.Create(requestBody)

        };

        return await SendAsync<TResponse>(

            request,

            cancellationToken);

    }

    public async Task<TResponse?> PostWithHeaderAsync<TRequest, TResponse>(
        string requestUri,
        TRequest requestBody,
        string headerName,
        string headerValue,
        CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, requestUri)
        {
            Content = JsonContent.Create(requestBody)
        };
        request.Headers.TryAddWithoutValidation(headerName, headerValue);
        return await SendAsync<TResponse>(request, cancellationToken);
    }

    public async Task<TResponse?> PostMultipartAsync<TResponse>(
        string requestUri,
        MultipartFormDataContent content,
        CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            requestUri)
        {
            Content = content
        };

        return await SendAsync<TResponse>(request, cancellationToken);
    }

    public async Task<byte[]?> DownloadAsync(
        string requestUri,
        CancellationToken cancellationToken = default)
    {
        var token = await GetRequiredAccessTokenAsync();

        using var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", token);
        request.Headers.TryAddWithoutValidation("X-Correlation-ID", Guid.NewGuid().ToString("N"));

        using var response = await _httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            if (IsAccessTokenExpired(token))
            {
                ExpireSessionAndRedirect();
                throw new SessionExpiredException();
            }

            throw await CreateApiExceptionAsync(response, cancellationToken);
        }

        if (!response.IsSuccessStatusCode)
        {
            throw await CreateApiExceptionAsync(response, cancellationToken);
        }

        return await response.Content.ReadAsByteArrayAsync(cancellationToken);
    }

    public async Task<TResponse?> PutAsync<TRequest, TResponse>(

        string requestUri,

        TRequest requestBody,

        CancellationToken cancellationToken = default)

    {

        using var request = new HttpRequestMessage(

            HttpMethod.Put,

            requestUri)

        {

            Content = JsonContent.Create(requestBody)

        };

        return await SendAsync<TResponse>(

            request,

            cancellationToken);

    }

    public async Task DeleteAsync(

        string requestUri,

        CancellationToken cancellationToken = default)

    {

        using var request = new HttpRequestMessage(

            HttpMethod.Delete,

            requestUri);

        var token = await GetRequiredAccessTokenAsync();

        request.Headers.Authorization =

            new AuthenticationHeaderValue("Bearer", token);

        request.Headers.TryAddWithoutValidation("X-Correlation-ID", Guid.NewGuid().ToString("N"));

        using var response = await _httpClient.SendAsync(
            request,
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            if (IsAccessTokenExpired(token))
            {
                ExpireSessionAndRedirect();
                throw new SessionExpiredException();
            }

            throw await CreateApiExceptionAsync(response, cancellationToken);
        }

        if (!response.IsSuccessStatusCode)
        {
            throw await CreateApiExceptionAsync(response, cancellationToken);
        }

    }

    private async Task<TResponse?> SendAsync<TResponse>(

        HttpRequestMessage request,

        CancellationToken cancellationToken)

    {

        var token = await GetRequiredAccessTokenAsync();

        request.Headers.Authorization =

            new AuthenticationHeaderValue("Bearer", token);

        request.Headers.TryAddWithoutValidation("X-Correlation-ID", Guid.NewGuid().ToString("N"));

        using var response = await _httpClient.SendAsync(

            request,

            cancellationToken);

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            if (IsAccessTokenExpired(token))
            {
                ExpireSessionAndRedirect();
                throw new SessionExpiredException();
            }

            throw await CreateApiExceptionAsync(response, cancellationToken);
        }

        if (!response.IsSuccessStatusCode)
        {
            throw await CreateApiExceptionAsync(response, cancellationToken);
        }

        if (response.StatusCode == HttpStatusCode.NoContent)

        {

            return default;

        }

        return await response.Content.ReadFromJsonAsync<TResponse>(

            cancellationToken: cancellationToken);

    }

    private async Task<string> GetRequiredAccessTokenAsync()
    {
        var token = await _sessionTokenAccessor.GetAccessTokenAsync();
        if (!string.IsNullOrWhiteSpace(token))
        {
            return token;
        }

        ExpireSessionAndRedirect();
        throw new SessionExpiredException();
    }

    private static bool IsAccessTokenExpired(string token)
    {
        // Read only the JWT payload expiry claim. Signature and issuer validation
        // remain the API's responsibility; this check only prevents treating an
        // unrelated 401 as proof that the browser session has expired.
        var segments = token.Split('.');
        if (segments.Length != 3)
        {
            return false;
        }

        try
        {
            var payload = segments[1]
                .Replace('-', '+')
                .Replace('_', '/');
            payload = payload.PadRight(
                payload.Length + ((4 - payload.Length % 4) % 4), '=');

            using var document = JsonDocument.Parse(
                Convert.FromBase64String(payload));
            if (!document.RootElement.TryGetProperty("exp", out var expiry) ||
                !expiry.TryGetInt64(out var expirySeconds))
            {
                return false;
            }

            var expiryUtc = DateTimeOffset.FromUnixTimeSeconds(expirySeconds);
            return expiryUtc <= DateTimeOffset.UtcNow;
        }
        catch (FormatException)
        {
            return false;
        }
        catch (JsonException)
        {
            return false;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    private void ExpireSessionAndRedirect()
    {
        if (_sessionExpiryRedirected)
        {
            return;
        }

        _sessionExpiryRedirected = true;
        _logger.LogInformation("Authenticated API session expired; redirecting to sign-in.");

        var current = new Uri(_navigation.Uri);
        var returnUrl = current.PathAndQuery;
        if (string.IsNullOrWhiteSpace(returnUrl) || returnUrl == "/")
        {
            returnUrl = "/dashboard";
        }

        var target = "/auth/session/expired?returnUrl=" + Uri.EscapeDataString(returnUrl);
        _navigation.NavigateTo(target, forceLoad: true);
    }

    private static async Task<ApiRequestException> CreateApiExceptionAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        string? traceId = response.Headers.TryGetValues("X-Correlation-ID", out var values)
            ? values.FirstOrDefault()
            : null;
        string message = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "The API did not authorize this request. Your sign-in session has not been cleared; retry or contact support if the problem continues.",
            HttpStatusCode.Forbidden => "You do not have permission to perform this action.",
            HttpStatusCode.NotFound => "The requested information could not be found.",
            HttpStatusCode.RequestEntityTooLarge => "The selected document is larger than the permitted size.",
            HttpStatusCode.TooManyRequests => "Too many requests. Wait a moment and try again.",
            HttpStatusCode.GatewayTimeout or HttpStatusCode.RequestTimeout or HttpStatusCode.ServiceUnavailable =>
                "The service is taking longer than expected. Your data has not been confirmed as saved. Retry in a moment.",
            _ when (int)response.StatusCode >= 500 => "The service could not complete your request. Please try again later.",
            _ => "The request could not be completed. Check the information and try again."
        };

        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            var root = document.RootElement;
            if (root.TryGetProperty("traceId", out var trace) && trace.ValueKind == JsonValueKind.String)
                traceId = trace.GetString() ?? traceId;
            if ((int)response.StatusCode < 500 && root.TryGetProperty("detail", out var detail) &&
                detail.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(detail.GetString()))
                message = detail.GetString()!;
            if ((int)response.StatusCode < 500 && root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Object)
            {
                var fieldMessages = errors.EnumerateObject()
                    .SelectMany(property => property.Value.ValueKind == JsonValueKind.Array
                        ? property.Value.EnumerateArray().Where(value => value.ValueKind == JsonValueKind.String)
                            .Select(value => $"{property.Name}: {value.GetString()}")
                        : Enumerable.Empty<string>())
                    .Take(8)
                    .ToArray();
                if (fieldMessages.Length > 0) message = string.Join(" ", fieldMessages);
            }
        }
        catch (JsonException) { }
        catch (IOException) { }

        return new ApiRequestException(response.StatusCode, message, traceId);
    }

}