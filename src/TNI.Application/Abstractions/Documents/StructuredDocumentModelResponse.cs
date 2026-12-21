namespace TNI.Application.Abstractions.Documents;

/// <summary>
/// Provider-independent response from a structured document model.
/// JsonContent contains the model's structured JSON output.
/// Provider metadata is retained for diagnostics and auditing.
/// </summary>

public sealed record StructuredDocumentModelResponse
{
    public string JsonContent { get; init; } = string.Empty;
    public string ProviderName { get; init; } = string.Empty;
    public string ModelId { get; init; } = string.Empty;

}

