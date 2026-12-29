namespace TNI.Blazor.Models.Applications;

public sealed record ApplicationDocumentItem(
    Guid DocumentId,
    [property: System.Text.Json.Serialization.JsonConverter(typeof(DocumentTypeIntJsonConverter))] int DocumentType,
    string OriginalFileName,
    int VersionNumber,
    [property: System.Text.Json.Serialization.JsonConverter(typeof(DocumentVerificationStatusIntJsonConverter))] int VerificationStatus,
    bool IsCurrent,
    bool IsPendingReplacement,
    DateTime UploadedAt,
    DateTime UpdatedAt,
    DateTime? VerifiedAt,
    bool IsAnalyzed = false,
    bool ReplacementUnlocked = false,
    string? ReplacementUnlockReason = null);
