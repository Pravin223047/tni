namespace TNI.Application.Abstractions.Documents;

/// <summary>
/// Describes the information expected from a particular document type.
/// This is an extraction contract, not a reimbursement policy.
/// </summary>

public sealed record DocumentSemanticSchema
{   
    public string DocumentType { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string ExtractionInstructions { get; init; } = string.Empty;
    public IReadOnlyList<DocumentSemanticFieldDefinition> Fields { get; init; } = [];

}

/// <summary>
/// Defines one business field that a semantic extractor should identify.
/// </summary>

public sealed record DocumentSemanticFieldDefinition
{
    public string Name { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string DataType { get; init; } = "string";
    public bool IsRequired { get; init; }
    public bool IsRepeatable { get; init; }
}
 