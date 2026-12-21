namespace TNI.Application.Abstractions.Documents;
/// <summary>
/// Contains provider-independent extracted content and provider metadata.
/// Provider metadata is retained for diagnostics and extraction auditing.
/// </summary>
public sealed record DocumentContentExtractionResult
{
    public string ProviderName { get; init; } = string.Empty;
    public string ModelId { get; init; } = string.Empty;
    public DocumentContent Content { get; init; } = new();
}