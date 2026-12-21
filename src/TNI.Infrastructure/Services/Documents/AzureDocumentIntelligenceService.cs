using Azure;

using Azure.AI.DocumentIntelligence;

using Microsoft.Extensions.Options;

using TNI.Application.Abstractions.Documents;

using TNI.Infrastructure.Configuration;

namespace TNI.Infrastructure.Services.Documents;

public sealed class AzureDocumentIntelligenceService : IDocumentContentExtractor

{

    private const string ProviderName = "AzureDocumentIntelligence";

    private readonly DocumentIntelligenceClient _client;

    private readonly DocumentIntelligenceOptions _options;

    public AzureDocumentIntelligenceService(

        DocumentIntelligenceClient client,

        IOptions<DocumentIntelligenceOptions> options)

    {

        _client = client;

        _options = options.Value;

    }

    public async Task<DocumentContentExtractionResult> ExtractAsync(

        Stream document,

        DocumentExtractionPurpose purpose,

        CancellationToken cancellationToken = default)

    {

        ArgumentNullException.ThrowIfNull(document);

        var modelId = purpose switch

        {

            DocumentExtractionPurpose.Receipt => _options.ReceiptModelId,

            DocumentExtractionPurpose.Layout => _options.LayoutModelId,

            _ => throw new ArgumentOutOfRangeException(

                nameof(purpose),

                purpose,

                "Unsupported document extraction purpose.")

        };

        var content = await AnalyzeAsync(

            document,

            modelId,

            cancellationToken);

        return new DocumentContentExtractionResult

        {

            ProviderName = ProviderName,

            ModelId = modelId,

            Content = content

        };

    }

    private async Task<DocumentContent> AnalyzeAsync(

        Stream document,

        string modelId,

        CancellationToken cancellationToken)

    {

        if (!document.CanRead)

        {

            throw new ArgumentException(

                "The document stream must be readable.",

                nameof(document));

        }

        if (string.IsNullOrWhiteSpace(modelId))

        {

            throw new InvalidOperationException(

                "Document Intelligence model ID is not configured.");

        }

        using var memoryStream = new MemoryStream();

        await document.CopyToAsync(

            memoryStream,

            cancellationToken);

        if (memoryStream.Length == 0)

        {

            throw new ArgumentException(

                "The document stream is empty.",

                nameof(document));

        }

        var binaryData = BinaryData.FromBytes(

            memoryStream.ToArray());

        Operation<AnalyzeResult> operation =

            await _client.AnalyzeDocumentAsync(

                WaitUntil.Completed,

                modelId,

                binaryData,

                cancellationToken);

        return MapResult(operation.Value);

    }

    private static DocumentContent MapResult(AnalyzeResult result)

    {

        var fields = new List<DocumentContentField>();

        foreach (var analyzedDocument in result.Documents)

        {

            foreach (var field in analyzedDocument.Fields)

            {

                fields.Add(new DocumentContentField

                {

                    Name = field.Key,

                    Value = field.Value.Content ?? string.Empty,

                    Confidence = field.Value.Confidence

                });

            }

        }

        var pages = result.Pages

            .Select(page => new DocumentContentPage

            {

                PageNumber = page.PageNumber,

                Content = string.Join(

                    Environment.NewLine,

                    page.Lines.Select(line => line.Content))

            })

            .ToList();

        var tables = result.Tables

            .Select(MapTable)

            .ToList();

        return new DocumentContent

        {

            Text = result.Content ?? string.Empty,

            Fields = fields,

            Pages = pages,

            Tables = tables

        };

    }

    private static DocumentContentTable MapTable(

        DocumentTable table)

    {

        var rows = Enumerable

            .Range(0, table.RowCount)

            .Select(_ => new string[table.ColumnCount])

            .ToArray();

        foreach (var cell in table.Cells)

        {

            if (cell.RowIndex >= 0 &&

                cell.RowIndex < table.RowCount &&

                cell.ColumnIndex >= 0 &&

                cell.ColumnIndex < table.ColumnCount)

            {

                rows[cell.RowIndex][cell.ColumnIndex] =

                    cell.Content ?? string.Empty;

            }

        }

        return new DocumentContentTable

        {

            RowCount = table.RowCount,

            ColumnCount = table.ColumnCount,

            Rows = rows

                .Select(row =>

                    (IReadOnlyList<string>)row.ToList())

                .ToList()

        };

    }

}
