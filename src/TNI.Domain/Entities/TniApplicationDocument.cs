using TNI.Domain.Enums;
namespace TNI.Domain.Entities;

public class TniApplicationDocument
{
    // Maximum allowed document size: 10 MB
    public const long MaxFileSizeBytes = 10 * 1024 * 1024;
    // Primary key
    public Guid Id { get; private set; }
    // Application relationship
    public Guid ApplicationId { get; private set; }
    // Employee who uploaded the document
    public Guid UploadedByUserId { get; private set; }
    // Document information
    public TniDocumentType DocumentType { get; private set; }
    public string OriginalFileName { get; private set; } = string.Empty;
    public string StorageKey { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = string.Empty;
    public long FileSizeBytes { get; private set; }
    public string Sha256Hash { get; private set; } = string.Empty;
    // Document versioning information
    public int VersionNumber { get; private set; } = 1;
    public bool IsCurrent { get; private set; } = true;
    public bool IsPendingReplacement { get; private set; }
    public DateTime? SupersededAt { get; private set; }
    public Guid? ReplacedByDocumentId { get; private set; }
    // Verification information
    public DocumentVerificationStatus VerificationStatus { get; private set; }
    public string? VerificationNotes { get; private set; }
    public DateTime? VerifiedAt { get; private set; }
    public DateTime? ReplacementUnlockedAtUtc { get; private set; }
    public Guid? ReplacementUnlockedByUserId { get; private set; }
    public string? ReplacementUnlockReason { get; private set; }
    public bool IsReplacementUnlocked => ReplacementUnlockedAtUtc.HasValue;
    // Processing and retry information
    public int ProcessingAttemptCount { get; private set; }
    public DateTime? ProcessingStartedAt { get; private set; }
    public DateTime? ProcessingHeartbeatAt { get; private set; }
    public DateTime? LastFailureAt { get; private set; }
    public string? LastFailureReason { get; private set; }
    public DateTime? NextRetryAt { get; private set; }
    public Guid? AnalysisLeaseId { get; private set; }
    public DateTime? AnalysisLeaseExpiresAtUtc { get; private set; }
    // Audit information
    public DateTime UploadedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    // Required by Entity Framework Core
    private TniApplicationDocument()
    {
    }
    // Factory method
    public static TniApplicationDocument Create(
        Guid applicationId,
        Guid uploadedByUserId,
        TniDocumentType documentType,
        string originalFileName,
        string storageKey,
        string sha256Hash,
        string contentType,
        long fileSizeBytes)
    {
        if (applicationId == Guid.Empty)
        {
            throw new ArgumentException(
                "A valid application ID is required.",
                nameof(applicationId));
        }
        if (uploadedByUserId == Guid.Empty)
        {
            throw new ArgumentException(
                "A valid uploader user ID is required.",
                nameof(uploadedByUserId));
        }
        if (!Enum.IsDefined(documentType))
        {
            throw new ArgumentOutOfRangeException(
                nameof(documentType),
                "Invalid document type.");
        }
        Required(originalFileName, nameof(originalFileName));
        Required(storageKey, nameof(storageKey));
        Required(contentType, nameof(contentType));
        if (originalFileName.Length > 255)
        {
            throw new ArgumentException(
                "Original filename cannot exceed 255 characters.",
                nameof(originalFileName));
        }
        if (storageKey.Length > 500)
        {
            throw new ArgumentException(
                "Storage key cannot exceed 500 characters.",
                nameof(storageKey));
        }
        if (contentType.Length > 150)
        {
            throw new ArgumentException(
                "Content type cannot exceed 150 characters.",
                nameof(contentType));
        }
        if (fileSizeBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(fileSizeBytes),
                "File size must be greater than zero.");
        }
        if (fileSizeBytes > MaxFileSizeBytes)
        {
            throw new ArgumentOutOfRangeException(
                nameof(fileSizeBytes),
                "Document size cannot exceed 10 MB.");
        }
        Required(sha256Hash, nameof(sha256Hash));
        if (sha256Hash.Length != 64 ||
            !sha256Hash.All(c => Uri.IsHexDigit(c)))
        {
            throw new ArgumentException(
                "A valid SHA-256 hash is required.",
                nameof(sha256Hash));
        }
        var now = DateTime.UtcNow;
        return new TniApplicationDocument
        {
            Id = Guid.NewGuid(),
            ApplicationId = applicationId,
            UploadedByUserId = uploadedByUserId,
            DocumentType = documentType,
            OriginalFileName = originalFileName.Trim(),
            StorageKey = storageKey.Trim(),
            ContentType = contentType.Trim(),
            FileSizeBytes = fileSizeBytes,
            Sha256Hash = sha256Hash.ToUpperInvariant(),
            VerificationStatus = DocumentVerificationStatus.Pending,
            UploadedAt = now,
            UpdatedAt = now
        };
    }
    // Create a replacement document without making it current
    public static TniApplicationDocument CreateReplacement(
        Guid applicationId,
        Guid uploadedByUserId,
        TniDocumentType documentType,
        string originalFileName,
        string storageKey,
        string sha256Hash,
        string contentType,
        long fileSizeBytes,
        int versionNumber)
    {
        if (versionNumber <= 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(versionNumber),
                "A replacement version must be greater than 1.");
        }
        var document = Create(
            applicationId,
            uploadedByUserId,
            documentType,
            originalFileName,
            storageKey,
            sha256Hash,
            contentType,
            fileSizeBytes);
        document.VersionNumber = versionNumber;
        document.IsCurrent = false;
        document.IsPendingReplacement = true;
        return document;
    }
    // Move document into verification processing
    public void StartProcessing()
    {
        if (VerificationStatus != DocumentVerificationStatus.Pending &&
            VerificationStatus != DocumentVerificationStatus.Failed)
        {
            throw new InvalidOperationException(
                "Only pending or failed documents can enter processing.");
        }
        if (VerificationStatus == DocumentVerificationStatus.Failed &&
            NextRetryAt.HasValue &&
            NextRetryAt.Value > DateTime.UtcNow)
        {
            throw new InvalidOperationException(
                "The document is not yet eligible for retry.");
        }
        var now = DateTime.UtcNow;
        VerificationStatus = DocumentVerificationStatus.Processing;
        ProcessingAttemptCount++;
        ProcessingStartedAt = now;
        ProcessingHeartbeatAt = now;
        NextRetryAt = null;
        UpdatedAt = now;
    }
    // Refresh the processing heartbeat
    public void RefreshProcessingHeartbeat()
    {
        EnsureProcessing();
        var now = DateTime.UtcNow;
        ProcessingHeartbeatAt = now;
        UpdatedAt = now;
    }
    // Mark document processing as failed
    public void MarkProcessingFailed(
        string failureReason,
        DateTime retryAt,
        int maxAttempts)
    {
        EnsureProcessing();
        Required(failureReason, nameof(failureReason));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxAttempts);
        var now = DateTime.UtcNow;
        VerificationStatus = DocumentVerificationStatus.Failed;
        LastFailureAt = now;
        LastFailureReason = NormalizeOptional(failureReason);
        ProcessingStartedAt = null;
        ProcessingHeartbeatAt = null;
        NextRetryAt = ProcessingAttemptCount < maxAttempts
            ? retryAt
            : null;
        UpdatedAt = now;
    }
    // Mark document as successfully verified
    public void MarkVerified(string? notes = null)
    {
        EnsureProcessing();
        var now = DateTime.UtcNow;
        VerificationStatus = DocumentVerificationStatus.Verified;
        VerificationNotes = NormalizeOptional(notes);
        VerifiedAt = now;
        ProcessingHeartbeatAt = null;
        UpdatedAt = now;
    }
    // Mark document as rejected
    public void MarkRejected(string reason)
    {
        EnsureProcessing();
        Required(reason, nameof(reason));
        var now = DateTime.UtcNow;
        VerificationStatus = DocumentVerificationStatus.Rejected;
        VerificationNotes = reason.Trim();
        VerifiedAt = now;
        ProcessingHeartbeatAt = null;
        UpdatedAt = now;
    }
    // Mark document for manual review
    public void MarkRequiresReview(string reason)
    {
        EnsureProcessing();
        Required(reason, nameof(reason));
        VerificationStatus = DocumentVerificationStatus.RequiresReview;
        VerificationNotes = reason.Trim();
        ProcessingHeartbeatAt = null;
        UpdatedAt = DateTime.UtcNow;
    }
    // Resolve a document that the automated verifier explicitly routed to HR.
    public void ResolveManualReview(bool verified, string notes)
    {
        // HR may resolve a document routed to manual review, recover a
        // failed/rejected document by verifying it, or reject a verified
        // document. Pending/processing documents are not awaiting HR
        // review yet, so resolving them would skip automated checks.
        if (VerificationStatus is DocumentVerificationStatus.Pending or DocumentVerificationStatus.Processing)
            throw new InvalidOperationException("This document is not awaiting manual review.");
        if (VerificationStatus == DocumentVerificationStatus.Verified && verified)
            throw new InvalidOperationException("This document is already verified.");
        if (VerificationStatus == DocumentVerificationStatus.Rejected && !verified)
            throw new InvalidOperationException("This document is already rejected.");
        Required(notes, nameof(notes));
        if (notes.Trim().Length > 2000)
            throw new ArgumentException("Manual review notes cannot exceed 2000 characters.", nameof(notes));

        var now = DateTime.UtcNow;
        VerificationStatus = verified ? DocumentVerificationStatus.Verified : DocumentVerificationStatus.Rejected;
        VerificationNotes = notes.Trim();
        VerifiedAt = now;
        ProcessingStartedAt = null;
        ProcessingHeartbeatAt = null;
        NextRetryAt = null;
        UpdatedAt = now;
    }
    public void UnlockReplacement(Guid actorUserId, string reason)
    {
        if (actorUserId == Guid.Empty) throw new ArgumentException("A valid HR user ID is required.", nameof(actorUserId));
        Required(reason, nameof(reason));
        if (!IsCurrent) throw new InvalidOperationException("Only the current document can be unlocked for replacement.");
        if (VerificationStatus != DocumentVerificationStatus.Verified)
            throw new InvalidOperationException("Only a verified document needs HR unlock; invalid or failed documents are already unlocked.");
        if (ReplacementUnlockedAtUtc is not null)
            throw new InvalidOperationException("This document is already unlocked for replacement.");
        ReplacementUnlockedAtUtc = DateTime.UtcNow;
        ReplacementUnlockedByUserId = actorUserId;
        ReplacementUnlockReason = reason.Trim()[..Math.Min(reason.Trim().Length, 1000)];
        UpdatedAt = DateTime.UtcNow;
    }
    public void ConsumeReplacementUnlock()
    {
        ReplacementUnlockedAtUtc = null;
        ReplacementUnlockedByUserId = null;
        ReplacementUnlockReason = null;
        UpdatedAt = DateTime.UtcNow;
    }
    // Mark document as a pending replacement candidate
    public void MarkAsPendingReplacement(int versionNumber)
    {
        if (versionNumber <= 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(versionNumber),
                "A replacement version must be greater than 1.");
        }
        if (IsCurrent)
        {
            throw new InvalidOperationException(
                "A current document cannot be marked as a replacement candidate.");
        }
        if (VerificationStatus != DocumentVerificationStatus.Pending)
        {
            throw new InvalidOperationException(
                "Only pending documents can become replacement candidates.");
        }
        VersionNumber = versionNumber;
        IsPendingReplacement = true;
        UpdatedAt = DateTime.UtcNow;
    }
    // Mark the previous version as superseded
    public void MarkAsSuperseded(Guid replacementDocumentId)
    {
        if (replacementDocumentId == Guid.Empty)
        {
            throw new ArgumentException(
                "A valid replacement document ID is required.",
                nameof(replacementDocumentId));
        }
        if (!IsCurrent)
        {
            throw new InvalidOperationException(
                "Only the current document can be superseded.");
        }
        if (replacementDocumentId == Id)
        {
            throw new InvalidOperationException(
                "A document cannot replace itself.");
        }
        IsCurrent = false;
        IsPendingReplacement = false;
        SupersededAt = DateTime.UtcNow;
        ReplacedByDocumentId = replacementDocumentId;
        UpdatedAt = DateTime.UtcNow;
    }
    // Activate a successfully verified replacement document
    public void ActivateReplacement()
    {
        if (!IsPendingReplacement)
        {
            throw new InvalidOperationException(
                "This document is not a pending replacement.");
        }
        if (IsCurrent)
        {
            throw new InvalidOperationException(
                "This document is already current.");
        }
        if (VerificationStatus != DocumentVerificationStatus.Verified)
        {
            throw new InvalidOperationException(
                "Only verified replacement documents can be activated.");
        }
        IsCurrent = true;
        IsPendingReplacement = false;
        UpdatedAt = DateTime.UtcNow;
    }
    // Cancel a pending replacement
    public void CancelReplacement()
    {
        if (!IsPendingReplacement)
        {
            throw new InvalidOperationException(
                "Only pending replacement documents can be cancelled.");
        }
        if (IsCurrent)
        {
            throw new InvalidOperationException(
                "A current document cannot be cancelled as a replacement.");
        }
        IsPendingReplacement = false;
        UpdatedAt = DateTime.UtcNow;
    }
    // Ensure document is currently being processed
    private void EnsureProcessing()
    {
        if (VerificationStatus != DocumentVerificationStatus.Processing)
        {
            throw new InvalidOperationException(
                "Only documents under processing can be updated.");
        }
    }
    // Validate required string values
    private static void Required(
        string? value,
        string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException(
                $"{parameterName} is required.",
                parameterName);
        }
    }
    // Normalize optional string values
    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? null
            : value.Trim();
    }
}