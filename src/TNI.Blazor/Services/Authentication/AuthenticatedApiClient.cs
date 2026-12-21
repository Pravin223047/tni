using System.Net;

using System.Net.Http.Headers;

using System.Net.Http.Json;

namespace TNI.Blazor.Services.Authentication;

public sealed class AuthenticatedApiClient

{

    private readonly HttpClient _httpClient;

    private readonly SessionTokenAccessor _sessionTokenAccessor;

    public AuthenticatedApiClient(

        HttpClient httpClient,

        SessionTokenAccessor sessionTokenAccessor)

    {

        _httpClient = httpClient;

        _sessionTokenAccessor = sessionTokenAccessor;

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
        var token = await _sessionTokenAccessor.GetAccessTokenAsync();
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new UnauthorizedAccessException(
                "Your session has expired. Please sign in again.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", token);

        using var response = await _httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"API request failed with status code {(int)response.StatusCode}.",
                null,
                response.StatusCode);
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

        var token = await _sessionTokenAccessor.GetAccessTokenAsync();

        if (string.IsNullOrWhiteSpace(token))

        {

            throw new UnauthorizedAccessException(

                "Your session has expired. Please sign in again.");

        }

        request.Headers.Authorization =

            new AuthenticationHeaderValue("Bearer", token);

        using var response = await _httpClient.SendAsync(

            request,

            cancellationToken);

        response.EnsureSuccessStatusCode();

    }

    private async Task<TResponse?> SendAsync<TResponse>(

        HttpRequestMessage request,

        CancellationToken cancellationToken)

    {

        var token = await _sessionTokenAccessor.GetAccessTokenAsync();

        if (string.IsNullOrWhiteSpace(token))

        {

            throw new UnauthorizedAccessException(

                "Your session has expired. Please sign in again.");

        }

        request.Headers.Authorization =

            new AuthenticationHeaderValue("Bearer", token);

        using var response = await _httpClient.SendAsync(

            request,

            cancellationToken);

        if (!response.IsSuccessStatusCode)

        {

            throw new HttpRequestException(

                $"API request failed with status code {(int)response.StatusCode}.",

                null,

                response.StatusCode);

        }

        if (response.StatusCode == HttpStatusCode.NoContent)

        {

            return default;

        }

        return await response.Content.ReadFromJsonAsync<TResponse>(

            cancellationToken: cancellationToken);

    }

}