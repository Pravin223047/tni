namespace TNI.Infrastructure.Configuration;

public sealed class DocumentIntelligenceOptions
{
    public const string SectionName = "AzureDocumentIntelligence";
    public string Endpoint { get; set; } = string.Empty;

    public string LayoutModelId { get; set; } = "prebuilt-layout";
    public string ReceiptModelId { get; set; } = "prebuilt-receipt";
}