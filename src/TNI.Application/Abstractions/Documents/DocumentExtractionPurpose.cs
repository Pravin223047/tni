namespace TNI.Application.Abstractions.Documents;

/// <summary>
/// Describes the extraction task requested by the application.
/// It does not identify or depend on a document-processing vendor.
/// </summary>

public enum DocumentExtractionPurpose
{
    Layout = 1,
    Receipt = 2
}
 