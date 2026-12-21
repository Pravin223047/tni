namespace TNI.Application.Abstractions.Documents;

public sealed record DocumentIntelligenceExtractionResult
{
    public string Content { get; init; } = string.Empty;
    public IReadOnlyList<DocumentIntelligenceExtractedField> Fields
    { get; init; } = [];
    public IReadOnlyList<DocumentIntelligencePage> Pages
    { get; init; } = [];
    public IReadOnlyList<DocumentIntelligenceTable> Tables
    { get; init; } = [];

}

public sealed record DocumentIntelligenceExtractedField
{
    public string Name { get; init; } = string.Empty;
    public string Value { get; init; } = string.Empty;
    public double? Confidence { get; init; }
    public int? PageNumber { get; init; }
}

public sealed record DocumentIntelligencePage
{
    public int PageNumber { get; init; }
    public string Content { get; init; } = string.Empty;
}

public sealed record DocumentIntelligenceTable
{
    public int RowCount { get; init; }
    public int ColumnCount { get; init; }
    public IReadOnlyList<IReadOnlyList<string>> Rows
    { get; init; } = [];
}
