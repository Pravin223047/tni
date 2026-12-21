namespace TNI.Infrastructure.Configuration;

public sealed class StructuredDocumentModelOptions

{

    public const string SectionName = "StructuredDocumentModel";

    public bool Enabled { get; set; } = false;

    public string Provider { get; set; } = "AzureAIFoundry";

    public string Endpoint { get; set; } = string.Empty;

    public string DeploymentName { get; set; } = string.Empty;

}
