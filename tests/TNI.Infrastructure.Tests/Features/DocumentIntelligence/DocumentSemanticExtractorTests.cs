using TNI.Application.Abstractions.Documents;

using TNI.Domain.Enums;

using TNI.Infrastructure.Services.Documents;

namespace TNI.Infrastructure.Tests.DocumentIntelligence;

public sealed class DocumentSemanticExtractorTests

{

    [Fact]

    public async Task ExtractAsync_ValidResponse_MapsFieldsAndCalculatesConfidence()

    {

        var schema = CreateSchema(

            new DocumentSemanticFieldDefinition

            {

                Name = "CandidateName",

                Description = "Name of the candidate"

            },

            new DocumentSemanticFieldDefinition

            {

                Name = "CertificationName",

                Description = "Name of the certification"

            });

        var model = new FakeStructuredDocumentModel("""

        {

          "fields": [

            {

              "name": "CandidateName",

              "value": "Pravin Kshirsagar",

              "confidence": 0.95,

              "evidence": "Candidate Name: Pravin Kshirsagar",

              "pageNumber": 1

            },

            {

              "name": "CertificationName",

              "value": "AB-100",

              "confidence": 0.85,

              "evidence": "Certification: AB-100",

              "pageNumber": 1

            }

          ]

        }

        """);

        var extractor = CreateExtractor(schema, model);

        var result = await extractor.ExtractAsync(

            TniDocumentType.ExamPaymentReceipt,

            new DocumentContent { Text = "Candidate Name: Pravin Kshirsagar" });

        Assert.Equal(2, result.Fields.Count);

        Assert.Equal("CandidateName", result.Fields[0].Name);

        Assert.Equal("Pravin Kshirsagar", result.Fields[0].Value);

        Assert.Equal(0.95, result.Fields[0].Confidence);

        Assert.Equal("Candidate Name: Pravin Kshirsagar", result.Fields[0].Evidence);

        Assert.Equal(1, result.Fields[0].PageNumber);

        Assert.Equal("CertificationName", result.Fields[1].Name);

        Assert.Equal("AB-100", result.Fields[1].Value);

        Assert.NotNull(result.OverallConfidence);

        Assert.Equal(0.90, result.OverallConfidence.Value, 10);

        Assert.Equal("FakeProvider", result.ProviderName);

        Assert.Equal("fake-model", result.ModelId);

    }

    [Fact]

    public async Task ExtractAsync_UnsupportedField_ThrowsInvalidOperationException()

    {

        var schema = CreateSchema(

            new DocumentSemanticFieldDefinition

            {

                Name = "CandidateName",

                Description = "Name of the candidate"

            });

        var model = new FakeStructuredDocumentModel("""

        {

          "fields": [

            {

              "name": "UnknownField",

              "value": "Some value",

              "confidence": 0.9,

              "evidence": "Some evidence",

              "pageNumber": 1

            }

          ]

        }

        """);

        var extractor = CreateExtractor(schema, model);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(

            () => extractor.ExtractAsync(

                TniDocumentType.ExamPaymentReceipt,

                new DocumentContent { Text = "Sample document" }));

        Assert.Contains("unsupported field", exception.Message);

    }

    [Fact]

    public async Task ExtractAsync_DuplicateNonRepeatableField_ThrowsInvalidOperationException()

    {

        var schema = CreateSchema(

            new DocumentSemanticFieldDefinition

            {

                Name = "CandidateName",

                Description = "Name of the candidate",

                IsRepeatable = false

            });

        var model = new FakeStructuredDocumentModel("""

        {

          "fields": [

            {

              "name": "CandidateName",

              "value": "Pravin",

              "confidence": 0.9,

              "evidence": "Candidate: Pravin",

              "pageNumber": 1

            },

            {

              "name": "CandidateName",

              "value": "Another Name",

              "confidence": 0.8,

              "evidence": "Candidate: Another Name",

              "pageNumber": 1

            }

          ]

        }

        """);

        var extractor = CreateExtractor(schema, model);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(

            () => extractor.ExtractAsync(

                TniDocumentType.ExamPaymentReceipt,

                new DocumentContent { Text = "Sample document" }));

        Assert.Contains("duplicate values", exception.Message);

    }

    [Fact]

    public async Task ExtractAsync_RepeatableField_PreservesAllOccurrences()

    {

        var schema = CreateSchema(

            new DocumentSemanticFieldDefinition

            {

                Name = "TransactionDate",

                Description = "Date of a transaction",

                IsRepeatable = true

            });

        var model = new FakeStructuredDocumentModel("""

        {

          "fields": [

            {

              "name": "TransactionDate",

              "value": "2026-12-01",

              "confidence": 0.95,

              "evidence": "Transaction date: 2026-12-01",

              "pageNumber": 1

            },

            {

              "name": "TransactionDate",

              "value": "2026-12-02",

              "confidence": 0.90,

              "evidence": "Transaction date: 2026-12-02",

              "pageNumber": 2

            }

          ]

        }

        """);

        var extractor = CreateExtractor(schema, model);

        var result = await extractor.ExtractAsync(

            TniDocumentType.BankStatement,

            new DocumentContent { Text = "Bank statement transactions" });

        Assert.Equal(2, result.Fields.Count);

        Assert.Equal("2026-12-01", result.Fields[0].Value);

        Assert.Equal("2026-12-02", result.Fields[1].Value);

    }

    [Fact]

    public async Task ExtractAsync_InvalidConfidence_ThrowsInvalidOperationException()

    {

        var schema = CreateSchema(

            new DocumentSemanticFieldDefinition

            {

                Name = "CandidateName",

                Description = "Name of the candidate"

            });

        var model = new FakeStructuredDocumentModel("""

        {

          "fields": [

            {

              "name": "CandidateName",

              "value": "Pravin",

              "confidence": 1.5,

              "evidence": "Candidate: Pravin",

              "pageNumber": 1

            }

          ]

        }

        """);

        var extractor = CreateExtractor(schema, model);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(

            () => extractor.ExtractAsync(

                TniDocumentType.ExamPaymentReceipt,

                new DocumentContent { Text = "Sample document" }));

        Assert.Contains("invalid confidence", exception.Message);

    }

    [Fact]

    public async Task ExtractAsync_InvalidPageNumber_ThrowsInvalidOperationException()

    {

        var schema = CreateSchema(

            new DocumentSemanticFieldDefinition

            {

                Name = "CandidateName",

                Description = "Name of the candidate"

            });

        var model = new FakeStructuredDocumentModel("""

        {

          "fields": [

            {

              "name": "CandidateName",

              "value": "Pravin",

              "confidence": 0.9,

              "evidence": "Candidate: Pravin",

              "pageNumber": 0

            }

          ]

        }

        """);

        var extractor = CreateExtractor(schema, model);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(

            () => extractor.ExtractAsync(

                TniDocumentType.ExamPaymentReceipt,

                new DocumentContent { Text = "Sample document" }));

        Assert.Contains("invalid page number", exception.Message);

    }

    [Fact]

    public async Task ExtractAsync_EmptyDocumentText_ThrowsArgumentException()

    {

        var schema = CreateSchema(

            new DocumentSemanticFieldDefinition

            {

                Name = "CandidateName",

                Description = "Name of the candidate"

            });

        var model = new FakeStructuredDocumentModel("{}");

        var extractor = CreateExtractor(schema, model);

        await Assert.ThrowsAsync<ArgumentException>(

            () => extractor.ExtractAsync(

                TniDocumentType.ExamPaymentReceipt,

                new DocumentContent()));

    }

    private static DocumentSemanticExtractor CreateExtractor(

        DocumentSemanticSchema schema,

        FakeStructuredDocumentModel model)

    {

        return new DocumentSemanticExtractor(

            new FakeDocumentSemanticSchemaProvider(schema),

            model);

    }

    private static DocumentSemanticSchema CreateSchema(

        params DocumentSemanticFieldDefinition[] fields)

    {

        return new DocumentSemanticSchema

        {

            DocumentType = "Exam payment receipt",

            Description = "A document containing exam payment details.",

            ExtractionInstructions = "Extract the requested fields.",

            Fields = fields

        };

    }

    private sealed class FakeDocumentSemanticSchemaProvider(

        DocumentSemanticSchema schema)

        : IDocumentSemanticSchemaProvider

    {

        public DocumentSemanticSchema GetSchema(TniDocumentType documentType)

        {

            return schema;

        }

    }

    private sealed class FakeStructuredDocumentModel(string jsonContent)

        : IStructuredDocumentModel

    {

        public StructuredDocumentModelRequest? LastRequest { get; private set; }

        public Task<StructuredDocumentModelResponse> GenerateStructuredResponseAsync(

            StructuredDocumentModelRequest request,

            CancellationToken cancellationToken = default)

        {

            LastRequest = request;

            return Task.FromResult(new StructuredDocumentModelResponse

            {

                JsonContent = jsonContent,

                ProviderName = "FakeProvider",

                ModelId = "fake-model"

            });

        }

    }

}
 