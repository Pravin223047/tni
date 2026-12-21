namespace TNI.Application.Abstractions.Documents;

/// <summary>
/// Provider-independent representation of extracted document content.
/// This contract must not contain Azure SDK or other vendor-specific types.
/// </summary>

public sealed record DocumentContent
{
    public string Text { get; init; } = string.Empty;
    public IReadOnlyList<DocumentContentField> Fields { get; init; } = [];
    public IReadOnlyList<DocumentContentPage> Pages { get; init; } = [];
    public IReadOnlyList<DocumentContentTable> Tables { get; init; } = [];
}

public sealed record DocumentContentField
{
    public string Name { get; init; } = string.Empty;
    public string Value { get; init; } = string.Empty;
    public double? Confidence { get; init; }
    public int? PageNumber { get; init; }
}

public sealed record DocumentContentPage
{
    public int PageNumber { get; init; }
    public string Content { get; init; } = string.Empty;
}

public sealed record DocumentContentTable
{
    public int RowCount { get; init; }
    public int ColumnCount { get; init; }
    public IReadOnlyList<IReadOnlyList<string>> Rows { get; init; } = [];
}
