using Azure.AI.DocumentIntelligence;

using Azure.Identity;

using Microsoft.Extensions.Options;

using TNI.Infrastructure.Configuration;

using TNI.Infrastructure.Services.Documents;

using Xunit;

namespace TNI.Infrastructure.IntegrationTests;

public sealed class AzureDocumentIntelligenceTests

{

    private readonly AzureDocumentIntelligenceService _service;

    private readonly string _receiptPath;

    public AzureDocumentIntelligenceTests()

    {

        var endpoint = Environment.GetEnvironmentVariable(

            "AZUREDOCUMENTINTELLIGENCE_ENDPOINT");

        _receiptPath = Environment.GetEnvironmentVariable(

            "TNI_TEST_RECEIPT_PATH") ?? string.Empty;

        if (string.IsNullOrWhiteSpace(endpoint))

        {

            throw new InvalidOperationException(

                "AZUREDOCUMENTINTELLIGENCE_ENDPOINT is not configured.");

        }

        if (string.IsNullOrWhiteSpace(_receiptPath) ||

            !File.Exists(_receiptPath))

        {

            throw new InvalidOperationException(

                "TNI_TEST_RECEIPT_PATH must point to an existing PDF.");

        }

        var options = new DocumentIntelligenceOptions

        {

            Endpoint = endpoint,

            LayoutModelId = "prebuilt-layout",

            ReceiptModelId = "prebuilt-receipt"

        };

        var client = new DocumentIntelligenceClient(
            new Uri(options.Endpoint),
            new AzureCliCredential());

        _service = new AzureDocumentIntelligenceService(

            client,

            Options.Create(options));

    }

    [Fact]

    public async Task AnalyzeLayoutAsync_ShouldExtractDocumentContent()

    {

        await using var stream = File.OpenRead(_receiptPath);

        var result = await _service.AnalyzeLayoutAsync(stream);

        Assert.NotNull(result);

        Assert.False(string.IsNullOrWhiteSpace(result.Content));

        Assert.NotEmpty(result.Pages);

    }

    [Fact]

    public async Task AnalyzeReceiptAsync_ShouldExtractReceiptContent()

    {

        await using var stream = File.OpenRead(_receiptPath);

        var result = await _service.AnalyzeReceiptAsync(stream);

        Assert.NotNull(result);

        Assert.False(string.IsNullOrWhiteSpace(result.Content));

    }

}