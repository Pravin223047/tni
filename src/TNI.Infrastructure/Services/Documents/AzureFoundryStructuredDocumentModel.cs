using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Azure.Core;
using Microsoft.Extensions.Options;
using TNI.Application.Abstractions.Documents;
using TNI.Infrastructure.Configuration;

namespace TNI.Infrastructure.Services.Documents;

public sealed class AzureFoundryStructuredDocumentModel
    : IStructuredDocumentModel
{
    private const string TokenScope =
        "https://ai.azure.com/.default";
    private readonly HttpClient _httpClient;
    private readonly TokenCredential _credential;
    private readonly StructuredDocumentModelOptions _options;
    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);
    public AzureFoundryStructuredDocumentModel(
        HttpClient httpClient,
        TokenCredential credential,
        IOptions<StructuredDocumentModelOptions> options)
    {
        _httpClient = httpClient;
        _credential = credential;
        _options = options.Value;
    }
    public async Task<StructuredDocumentModelResponse>
        GenerateStructuredResponseAsync(
            StructuredDocumentModelRequest request,
            CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!_options.Enabled)
        {
            throw new InvalidOperationException(
                "Structured document model is disabled.");
        }
        if (!string.Equals(
                _options.Provider,
                "AzureAIFoundry",
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Unsupported structured model provider: {_options.Provider}");
        }
        if (string.IsNullOrWhiteSpace(_options.Endpoint) ||
            string.IsNullOrWhiteSpace(_options.DeploymentName))
        {
            throw new InvalidOperationException(
                "Azure AI Foundry endpoint and deployment name must be configured.");
        }
        if (string.IsNullOrWhiteSpace(request.SchemaName) ||
            string.IsNullOrWhiteSpace(request.SchemaJson) ||
            string.IsNullOrWhiteSpace(request.SystemInstructions) ||
            string.IsNullOrWhiteSpace(request.DocumentText))
        {
            throw new ArgumentException(
                "Structured model request contains missing required values.",
                nameof(request));
        }
        using var documentSchema =
            JsonDocument.Parse(request.SchemaJson);
        var endpoint = BuildResponsesEndpoint(_options.Endpoint);
        var token = await _credential.GetTokenAsync(
            new TokenRequestContext([TokenScope]),
            cancellationToken);
        using var httpRequest = new HttpRequestMessage(
            HttpMethod.Post,
            endpoint);
        httpRequest.Headers.Authorization =
            new AuthenticationHeaderValue(
                "Bearer",
                token.Token);
        httpRequest.Content = JsonContent.Create(new
        {
            model = _options.DeploymentName,
            input = new object[]
            {
                new
                {
                    role = "system",
                    content = new object[]
                    {
                        new
                        {
                            type = "input_text",
                            text = request.SystemInstructions
                        }
                    }
                },
                new
                {
                    role = "user",
                    content = new object[]
                    {
                        new
                        {
                            type = "input_text",
                            text = request.DocumentText
                        }
                    }
                }
            },
            text = new
            {
                format = new
                {
                    type = "json_schema",
                    name = request.SchemaName,
                    strict = true,
                    schema = documentSchema.RootElement
                }
            }
        });
        using var response = await _httpClient.SendAsync(
            httpRequest,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var errorContent = await response.Content.ReadAsStringAsync(
                cancellationToken);
            throw new HttpRequestException(
                $"Azure AI Foundry request failed with HTTP " +
                $"{(int)response.StatusCode} ({response.StatusCode}). " +
                $"Response: {LimitErrorContent(errorContent)}",
                null,
                response.StatusCode);
        }
        await using var responseStream =
            await response.Content.ReadAsStreamAsync(
                cancellationToken);
        using var responseJson = await JsonDocument.ParseAsync(
            responseStream,
            cancellationToken: cancellationToken);
        var root = responseJson.RootElement;
        var status = GetString(root, "status");
        if (!string.Equals(
                status,
                "completed",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Azure AI Foundry returned an incomplete response. " +
                $"Status: {status ?? "unknown"}.");
        }
        var jsonContent = ExtractOutputText(root);
        if (string.IsNullOrWhiteSpace(jsonContent))
        {
            throw new InvalidOperationException(
                "Azure AI Foundry returned no structured JSON output.");
        }
        return new StructuredDocumentModelResponse
        {
            JsonContent = jsonContent,
            ProviderName = "AzureAIFoundry",
            ModelId = GetString(root, "model")
                ?? _options.DeploymentName
        };
    }
    private static Uri BuildResponsesEndpoint(string endpoint)
    {
        if (!Uri.TryCreate(
                endpoint.TrimEnd('/'),
                UriKind.Absolute,
                out var baseUri) ||
            baseUri.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException(
                "Azure AI Foundry endpoint must be a valid HTTPS URL.");
        }
        if (baseUri.AbsolutePath.EndsWith(
                "/openai/v1/responses",
                StringComparison.OrdinalIgnoreCase))
        {
            return baseUri;
        }
        if (baseUri.AbsolutePath.EndsWith(
                "/openai/v1",
                StringComparison.OrdinalIgnoreCase))
        {
            return new Uri(
                $"{baseUri.AbsoluteUri.TrimEnd('/')}/responses");
        }
        return new Uri(
            $"{baseUri.AbsoluteUri.TrimEnd('/')}/openai/v1/responses");
    }
    private static string ExtractOutputText(JsonElement root)
    {
        if (!root.TryGetProperty("output", out var output) ||
            output.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException(
                "Azure AI Foundry response does not contain an output array.");
        }
        var outputTexts = new List<string>();
        foreach (var outputItem in output.EnumerateArray())
        {
            if (!outputItem.TryGetProperty(
                   "content",
                    out var content) ||
                content.ValueKind != JsonValueKind.Array)
            {
                continue;
            }
            foreach (var contentItem in content.EnumerateArray())
            {
                var type = GetString(contentItem, "type");
                if (type is not ("output_text" or "text"))
                {
                    continue;
                }
                var text = GetString(contentItem, "text");
                if (!string.IsNullOrWhiteSpace(text))
                {
                    outputTexts.Add(text);
                }
            }
        }
        return string.Join(Environment.NewLine, outputTexts);
    }
    private static string? GetString(
        JsonElement element,
        string propertyName)
    {
        if (!element.TryGetProperty(
                propertyName,
                out var property) ||
            property.ValueKind != JsonValueKind.String)
        {
            return null;
        }
        return property.GetString();
    }
    private static string LimitErrorContent(string content)
    {
        const int maximumLength = 2000;
        return content.Length <= maximumLength
            ? content
            : content[..maximumLength];
    }
}