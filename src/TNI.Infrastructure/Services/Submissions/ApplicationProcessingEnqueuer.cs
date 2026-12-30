using TNI.Application.Abstractions.Persistence;
using TNI.Application.Abstractions.Processing;
using TNI.Domain.Entities;
using TNI.Domain.Enums;

namespace TNI.Infrastructure.Services.Submissions;

/// <summary>Queues a claim only after all four required document types (current or latest pending replacement) have been persisted.</summary>
public sealed class ApplicationProcessingEnqueuer : IApplicationProcessingEnqueuer
{
    private static readonly TniDocumentType[] RequiredTypes =
    [
        TniDocumentType.SponsorshipApprovalLetter,
        TniDocumentType.BankStatement,
        TniDocumentType.ExamPaymentReceipt,
        TniDocumentType.ExamCertificate
    ];

    private readonly ITniApplicationDocumentRepository _documents;
    private readonly ITniApplicationProcessingJobRepository _jobs;

    public ApplicationProcessingEnqueuer(ITniApplicationDocumentRepository documents, ITniApplicationProcessingJobRepository jobs)
    { _documents = documents; _jobs = jobs; }

    public async Task<bool> EnqueueWhenReadyAsync(TniApplication application, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(application);
        if (application.Status is TniApplicationStatus.Approved or TniApplicationStatus.Rejected
            or TniApplicationStatus.Draft) return false;
        var documents = await _documents.GetByApplicationIdAsync(application.Id, cancellationToken);
        // UnderReview/InformationRequested claims queue only to activate a
        // pending replacement and refresh assessment; decision is untouched.
        if (application.Status is not (TniApplicationStatus.Submitted or TniApplicationStatus.DocumentReviewRequired) &&
            !documents.Any(document => document.IsPendingReplacement)) return false;
        var currentTypes = documents.Where(document => document.IsCurrent || document.IsPendingReplacement).Select(document => document.DocumentType).ToHashSet();
        if (!RequiredTypes.All(currentTypes.Contains)) return false;
        await _jobs.EnqueueAsync(application.Id, ApplicationProcessingJobKeys.ForApplicationState(application), ct: cancellationToken);
        return true;
    }
}
