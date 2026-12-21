namespace TNI.Domain.Entities;

public sealed class TniNormalizedDocumentExtraction

{
    public Guid Id { get; private set; }
    public Guid ExtractionId { get; private set; }
    public string DocumentType { get; private set; } = string.Empty;
    public string NormalizedDataJson { get; private set; } = "{}";
    public string MissingFieldsJson { get; private set; } = "[]";
    public double? OverallConfidence { get; private set; }
    public DateTime NormalizedAt { get; private set; }
    private TniNormalizedDocumentExtraction()
    {
    }
    public static TniNormalizedDocumentExtraction Create(
        Guid extractionId,
        string documentType,
        string normalizedDataJson,
        string missingFieldsJson,
        double? overallConfidence)
    {
        if (extractionId == Guid.Empty)
            throw new ArgumentException(
                "Extraction ID is required.",
                nameof(extractionId));
        if (string.IsNullOrWhiteSpace(documentType))
            throw new ArgumentException(
                "Document type is required.",
                nameof(documentType));
        if (string.IsNullOrWhiteSpace(normalizedDataJson))
            throw new ArgumentException(
                "Normalized data is required.",
                nameof(normalizedDataJson));
        if (string.IsNullOrWhiteSpace(missingFieldsJson))
            throw new ArgumentException(
                "Missing fields data is required.",
                nameof(missingFieldsJson));
        if (overallConfidence is < 0 or > 1)
            throw new ArgumentOutOfRangeException(
                nameof(overallConfidence));
        return new TniNormalizedDocumentExtraction
        {
            Id = Guid.NewGuid(),
            ExtractionId = extractionId,
            DocumentType = documentType.Trim(),
            NormalizedDataJson = normalizedDataJson,
            MissingFieldsJson = missingFieldsJson,
            OverallConfidence = overallConfidence,
            NormalizedAt = DateTime.UtcNow
        };
    }
}
