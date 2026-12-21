using TNI.Domain.Enums;

namespace TNI.Application.Features.Applications.Queries.GetApplicationDocumentHistory;
public sealed record ApplicationDocumentHistoryItem(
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
   DateTime? SupersededAt,
   Guid? ReplacedByDocumentId
);