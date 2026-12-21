namespace TNI.Blazor.Models.Applications;

public sealed record AnalyzeDocumentResponse(
    Guid ExtractionId,
    Guid DocumentId,
    string ModelId,
    int ExtractedFieldCount,
    int PageCount,
    int TableCount,
    DateTime AnalyzedAt);
