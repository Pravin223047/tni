using System.Net;

using System.Net.Http.Headers;

using System.Text;

using Azure.Core;

using Microsoft.Extensions.Options;

using TNI.Application.Abstractions.Documents;

using TNI.Infrastructure.Configuration;

using TNI.Infrastructure.Services.Documents;

using Xunit;

namespace TNI.Infrastructure.Tests.DocumentIntelligence;

public sealed class AzureFoundryStructuredDocumentModelTests

{

    private const string Endpoint = "https://example.services.ai.azure.com";

    private const string Deployment = "test-deployment";

    private const string Token = "test-access-token";

    private static StructuredDocumentModelOptions CreateOptions(

        bool enabled = true,

        string provider = "AzureAIFoundry",

        string? endpoint = null,

        string? deployment = null)

    {

        return new StructuredDocumentModelOptions

        {

            Enabled = enabled,

            Provider = provider,

            Endpoint = endpoint ?? Endpoint,

            DeploymentName = deployment ?? Deployment

        };

    }

    private static StructuredDocumentModelRequest CreateRequest()

    {

        return new StructuredDocumentModelRequest

        {

            SchemaName = "tni_test",

            SchemaJson = """

            {

                "type": "object",

                "properties": {

                    "name": { "type": "string" }

                },

                "required": ["name"],

                "additionalProperties": false

            }

            """,

            SystemInstructions = "Extract the requested information.",

            DocumentText = "Employee name: Pravin"

        };

    }

    private static AzureFoundryStructuredDocumentModel CreateModel(

        HttpMessageHandler handler,

        StructuredDocumentModelOptions? options = null)

    {

        return new AzureFoundryStructuredDocumentModel(

            new HttpClient(handler),

            new FakeTokenCredential(),

            Options.Create(options ?? CreateOptions()));

    }

    [Fact]

    public async Task GenerateStructuredResponseAsync_ReturnsStructuredOutput()

    {

        const string jsonOutput = """{"name":"Pravin"}""";

        var handler = new FakeHttpMessageHandler(_ =>

            new HttpResponseMessage(HttpStatusCode.OK)

            {

                Content = new StringContent(

                    """

                    {

                        "status": "completed",

                        "model": "test-model",

                        "output": [

                            {

                                "content": [

                                    {

                                        "type": "output_text",

                                        "text": "{\"name\":\"Pravin\"}"

                                    }

                                ]

                            }

                        ]

                    }

                    """,

                    Encoding.UTF8,

                    "application/json")

            });

        var model = CreateModel(handler);

        var result = await model.GenerateStructuredResponseAsync(

            CreateRequest());

        Assert.Equal(jsonOutput, result.JsonContent);

        Assert.Equal("AzureAIFoundry", result.ProviderName);

        Assert.Equal("test-model", result.ModelId);

    }

    [Fact]

    public async Task GenerateStructuredResponseAsync_SendsExpectedRequest()

    {

        HttpRequestMessage? capturedRequest = null;

        string? capturedBody = null;

        var handler = new FakeHttpMessageHandler(async request =>

        {

            capturedRequest = request;

            capturedBody = await request.Content!.ReadAsStringAsync();

            return CreateSuccessResponse();

        });

        var model = CreateModel(handler);

        await model.GenerateStructuredResponseAsync(CreateRequest());

        Assert.NotNull(capturedRequest);

        Assert.Equal(HttpMethod.Post, capturedRequest.Method);

        Assert.Equal(

            $"{Endpoint}/openai/v1/responses",

            capturedRequest.RequestUri!.AbsoluteUri);

        Assert.Equal(

            "Bearer",

            capturedRequest.Headers.Authorization!.Scheme);

        Assert.Equal(

            Token,

            capturedRequest.Headers.Authorization.Parameter);

        using var body = System.Text.Json.JsonDocument.Parse(capturedBody!);

        var root = body.RootElement;

        Assert.Equal(

            Deployment,

            root.GetProperty("model").GetString());

        Assert.Equal(

            "json_schema",

            root.GetProperty("text")

                .GetProperty("format")

                .GetProperty("type")

                .GetString());

        Assert.Equal(

            "tni_test",

            root.GetProperty("text")

                .GetProperty("format")

                .GetProperty("name")

                .GetString());

        Assert.True(

            root.GetProperty("text")

                .GetProperty("format")

                .GetProperty("strict")

                .GetBoolean());

    }

    [Fact]

    public async Task GenerateStructuredResponseAsync_WhenDisabled_Throws()

    {

        var handler = new FakeHttpMessageHandler(_ =>

            CreateSuccessResponse());

        var model = CreateModel(

            handler,

            CreateOptions(enabled: false));

        await Assert.ThrowsAsync<InvalidOperationException>(

            () => model.GenerateStructuredResponseAsync(CreateRequest()));

        Assert.False(handler.RequestReceived);

    }

    [Fact]

    public async Task GenerateStructuredResponseAsync_WhenProviderUnsupported_Throws()

    {

        var model = CreateModel(

            new FakeHttpMessageHandler(_ => CreateSuccessResponse()),

            CreateOptions(provider: "UnsupportedProvider"));

        await Assert.ThrowsAsync<InvalidOperationException>(

            () => model.GenerateStructuredResponseAsync(CreateRequest()));

    }

    [Fact]

    public async Task GenerateStructuredResponseAsync_WhenHttpFails_ThrowsHttpRequestException()

    {

        var handler = new FakeHttpMessageHandler(_ =>

            new HttpResponseMessage(HttpStatusCode.BadRequest)

            {

                Content = new StringContent("Invalid request")

            });

        var model = CreateModel(handler);

        var exception = await Assert.ThrowsAsync<HttpRequestException>(

            () => model.GenerateStructuredResponseAsync(CreateRequest()));

        Assert.Equal(

            HttpStatusCode.BadRequest,

            exception.StatusCode);

        Assert.Contains("Invalid request", exception.Message);

    }

    [Fact]

    public async Task GenerateStructuredResponseAsync_WhenResponseIncomplete_Throws()

    {

        var handler = new FakeHttpMessageHandler(_ =>

            new HttpResponseMessage(HttpStatusCode.OK)

            {

                Content = new StringContent(

                    """{"status":"in_progress","output":[]}""")

            });

        var model = CreateModel(handler);

        await Assert.ThrowsAsync<InvalidOperationException>(

            () => model.GenerateStructuredResponseAsync(CreateRequest()));

    }

    [Fact]

    public async Task GenerateStructuredResponseAsync_WhenOutputMissing_Throws()

    {

        var handler = new FakeHttpMessageHandler(_ =>

            new HttpResponseMessage(HttpStatusCode.OK)

            {

                Content = new StringContent(

                    """{"status":"completed","output":[]}""")

            });

        var model = CreateModel(handler);

        await Assert.ThrowsAsync<InvalidOperationException>(

            () => model.GenerateStructuredResponseAsync(CreateRequest()));

    }

    [Fact]

    public async Task GenerateStructuredResponseAsync_WhenRequestInvalid_Throws()

    {

        var handler = new FakeHttpMessageHandler(_ =>

            CreateSuccessResponse());

        var model = CreateModel(handler);

        var request = new StructuredDocumentModelRequest

        {

            SchemaName = " ",

            SchemaJson = "{}",

            SystemInstructions = "Instructions",

            DocumentText = "Document"

        };

        await Assert.ThrowsAsync<ArgumentException>(

            () => model.GenerateStructuredResponseAsync(request));

        Assert.False(handler.RequestReceived);

    }

    [Fact]

    public async Task GenerateStructuredResponseAsync_WhenCancelled_PropagatesCancellation()

    {

        using var cancellation = new CancellationTokenSource();

        await cancellation.CancelAsync();

        var handler = new FakeHttpMessageHandler(_ =>

            CreateSuccessResponse());

        var model = CreateModel(handler);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(

            () => model.GenerateStructuredResponseAsync(

                CreateRequest(),

                cancellation.Token));

    }

    private static HttpResponseMessage CreateSuccessResponse()

    {

        return new HttpResponseMessage(HttpStatusCode.OK)

        {

            Content = new StringContent(

                """

                {

                    "status": "completed",

                    "model": "test-model",

                    "output": [

                        {

                            "content": [

                                {

                                    "type": "output_text",

                                    "text": "{\"name\":\"Pravin\"}"

                                }

                            ]

                        }

                    ]

                }

                """,

                Encoding.UTF8,

                "application/json")

        };

    }

    private sealed class FakeHttpMessageHandler(
        Func<HttpRequestMessage, Task<HttpResponseMessage>> responseFactory)
        : HttpMessageHandler
    {
        public FakeHttpMessageHandler(
            Func<HttpRequestMessage, HttpResponseMessage> responseFactory)
            : this(request => Task.FromResult(responseFactory(request)))
        {
        }

        public bool RequestReceived { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(

            HttpRequestMessage request,

            CancellationToken cancellationToken)

        {

            RequestReceived = true;

            cancellationToken.ThrowIfCancellationRequested();

            return await responseFactory(request);

        }

    }

    private sealed class FakeTokenCredential : TokenCredential

    {

        public override AccessToken GetToken(

            TokenRequestContext requestContext,

            CancellationToken cancellationToken)

        {

            return new AccessToken(

                Token,

                DateTimeOffset.UtcNow.AddHours(1));

        }

        public override ValueTask<AccessToken> GetTokenAsync(

            TokenRequestContext requestContext,

            CancellationToken cancellationToken)

        {

            return ValueTask.FromResult(

                new AccessToken(

                    Token,

                    DateTimeOffset.UtcNow.AddHours(1)));

        }

    }

}
