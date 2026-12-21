namespace TNI.Application.Features.DocumentIntelligence.Commands.AnalyzeApplicationDocument;

public sealed record AnalyzeApplicationDocumentResult(
   Guid ExtractionId,
   Guid DocumentId,
   string ModelId,
   int ExtractedFieldCount,
   int PageCount,
   int TableCount,
   DateTime AnalyzedAt
);