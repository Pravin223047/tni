namespace TNI.Blazor.Models.Applications;

public sealed record ApplicationDocumentHistoryItem(
    Guid DocumentId,
    int DocumentType,
    string OriginalFileName,
    int VersionNumber,
    int VerificationStatus,
    bool IsCurrent,
    bool IsPendingReplacement,
    DateTime UploadedAt,
    DateTime UpdatedAt,
    DateTime? VerifiedAt,
    DateTime? SupersededAt,
    Guid? ReplacedByDocumentId);
