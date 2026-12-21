using TNI.Domain.Enums;

namespace TNI.Domain.Entities;

/// <summary>

/// Stores the semantic interpretation of a raw document extraction.

/// Each record is linked to the exact raw extraction it was derived from.

/// </summary>

public sealed class TniSemanticDocumentExtraction

{

    public Guid Id { get; private set; }

    public Guid ExtractionId { get; private set; }

    public TniDocumentType DocumentType { get; private set; }

    public string ProviderName { get; private set; } = string.Empty;

    public string ModelId { get; private set; } = string.Empty;

    public string FieldsJson { get; private set; } = "[]";

    public double? OverallConfidence { get; private set; }

    public DateTime AnalyzedAt { get; private set; }

    private TniSemanticDocumentExtraction()

    {

    }

    public static TniSemanticDocumentExtraction Create(

        Guid extractionId,

        TniDocumentType documentType,

        string providerName,

        string modelId,

        string fieldsJson,

        double? overallConfidence)

    {

        if (extractionId == Guid.Empty)

            throw new ArgumentException(

                "Extraction ID is required.",

                nameof(extractionId));

        if (!Enum.IsDefined(documentType))

            throw new ArgumentOutOfRangeException(

                nameof(documentType));

        if (string.IsNullOrWhiteSpace(providerName))

            throw new ArgumentException(

                "Provider name is required.",

                nameof(providerName));

        if (string.IsNullOrWhiteSpace(modelId))

            throw new ArgumentException(

                "Model ID is required.",

                nameof(modelId));

        if (string.IsNullOrWhiteSpace(fieldsJson))

            throw new ArgumentException(

                "Semantic fields JSON is required.",

                nameof(fieldsJson));

        if (overallConfidence is < 0 or > 1)

            throw new ArgumentOutOfRangeException(

                nameof(overallConfidence));

        return new TniSemanticDocumentExtraction

        {

            Id = Guid.NewGuid(),

            ExtractionId = extractionId,

            DocumentType = documentType,

            ProviderName = providerName,

            ModelId = modelId,

            FieldsJson = fieldsJson,

            OverallConfidence = overallConfidence,

            AnalyzedAt = DateTime.UtcNow

        };

    }

}
 