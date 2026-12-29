using TNI.Domain.Enums;
namespace TNI.Application.Features.Applications.Queries.GetApplicationDocuments;
public sealed record ApplicationDocumentItem(
   Guid DocumentId,
   TniDocumentType DocumentType,
   string OriginalFileName,
   int VersionNumber,
   DocumentVerificationStatus VerificationStatus,
   bool IsCurrent,
   bool IsPendingReplacement,
   DateTime UploadedAt,
   DateTime UpdatedAt,
   DateTime? VerifiedAt,
   bool IsAnalyzed = false,
   bool ReplacementUnlocked = false,
   string? ReplacementUnlockReason = null
);