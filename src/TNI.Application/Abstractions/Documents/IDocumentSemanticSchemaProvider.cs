using TNI.Domain.Enums;

namespace TNI.Application.Abstractions.Documents;

/// <summary>
/// Provides the extraction schema for a supported TNI document type.
/// </summary>

public interface IDocumentSemanticSchemaProvider
{
    DocumentSemanticSchema GetSchema(TniDocumentType documentType);
}
