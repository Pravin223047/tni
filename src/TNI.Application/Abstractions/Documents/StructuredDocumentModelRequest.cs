namespace TNI.Application.Abstractions.Documents;

/// <summary>
/// Provider-independent request for extracting structured data from a document.
/// The schema and instructions are supplied by the Application layer.
/// </summary>

public sealed record StructuredDocumentModelRequest
{
    public string SchemaName { get; init; } = string.Empty;
    public string SchemaJson { get; init; } = string.Empty;
    public string SystemInstructions { get; init; } = string.Empty;
    public string DocumentText { get; init; } = string.Empty;

}
