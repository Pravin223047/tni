namespace TNI.Domain.Entities;
/// <summary>
/// Stores one immutable Azure Document Intelligence extraction result
/// for a specific uploaded document version.
/// </summary>
public sealed class TniDocumentExtraction
{
    public Guid Id { get; private set; }
    public Guid DocumentId { get; private set; }
    public string ModelId { get; private set; } = string.Empty;
    public string Content { get; private set; } = string.Empty;
    public string FieldsJson { get; private set; } = "[]";
    public string PagesJson { get; private set; } = "[]";
    public string TablesJson { get; private set; } = "[]";
    public DateTime AnalyzedAt { get; private set; }
    // EF Core
    private TniDocumentExtraction()
    {
    }
    public static TniDocumentExtraction Create(
        Guid documentId,
        string modelId,
        string content,
        string fieldsJson,
        string pagesJson,
        string tablesJson)
    {
        if (documentId == Guid.Empty)
        {
            throw new ArgumentException(
                "A valid document ID is required.",
                nameof(documentId));
        }
        if (string.IsNullOrWhiteSpace(modelId))
        {
            throw new ArgumentException(
                "A model ID is required.",
                nameof(modelId));
        }
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(fieldsJson);
        ArgumentNullException.ThrowIfNull(pagesJson);
        ArgumentNullException.ThrowIfNull(tablesJson);
        return new TniDocumentExtraction
        {
            Id = Guid.NewGuid(),
            DocumentId = documentId,
            ModelId = modelId.Trim(),
            Content = content,
            FieldsJson = fieldsJson,
            PagesJson = pagesJson,
            TablesJson = tablesJson,
            AnalyzedAt = DateTime.UtcNow
        };
    }
}