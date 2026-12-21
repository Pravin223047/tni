namespace TNI.Application.Abstractions.Documents;

/// <summary>

/// Contains provider-independent semantic extraction results.

/// Provider metadata is retained for diagnostics and auditing.

/// </summary>

public sealed record SemanticDocumentExtractionResult

{

    public string ProviderName { get; init; } = string.Empty;

    public string ModelId { get; init; } = string.Empty;

    public IReadOnlyList<SemanticDocumentField> Fields { get; init; } = [];

    public double? OverallConfidence { get; init; }

}
