namespace TNI.Application.Abstractions.Documents;
/// <summary>
/// Represents a semantically identified field extracted from a document.
/// Evidence and confidence are retained for traceability and review.
/// </summary>
public sealed record SemanticDocumentField
{
    public string Name { get; init; } = string.Empty;
    public string? Value { get; init; }
    public double? Confidence { get; init; }
    public string? Evidence { get; init; }
    public int? PageNumber { get; init; }
}