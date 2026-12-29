using Microsoft.Extensions.Logging;
using TNI.Application.Abstractions.Persistence;
using TNI.Application.Abstractions.Processing;
using TNI.Application.Abstractions.Verification;
using TNI.Application.Features.Assessment.Services;
using TNI.Application.Features.DocumentIntelligence;
using TNI.Application.Features.DocumentVerification;
using TNI.Domain.Entities;
using TNI.Domain.Enums;

namespace TNI.Infrastructure.Services.Processing;

/// <summary>Executes the trusted, system-actor document verification, extraction and assessment pipeline.</summary>
public sealed class ApplicationProcessingJobProcessor : IApplicationProcessingJobProcessor
{
    private readonly ITniApplicationRepository _applications;
    private readonly ITniApplicationDocumentRepository _documents;
    private readonly ISystemDocumentVerificationService _verification;
    private readonly ISystemDocumentAnalysisService _analysis;
    private readonly ISystemApplicationAssessmentService _assessment;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ITniApplicationWorkflowEventWriter _events;
    private readonly ILogger<ApplicationProcessingJobProcessor> _logger;

    public ApplicationProcessingJobProcessor(
        ITniApplicationRepository applications,
        ITniApplicationDocumentRepository documents,
        ISystemDocumentVerificationService verification,
        ISystemDocumentAnalysisService analysis,
        ISystemApplicationAssessmentService assessment,
        IUnitOfWork unitOfWork,
        ITniApplicationWorkflowEventWriter events,
        ILogger<ApplicationProcessingJobProcessor> logger)
    {
        _applications = applications;
        _documents = documents;
        _verification = verification;
        _analysis = analysis;
        _assessment = assessment;
        _unitOfWork = unitOfWork;
        _events = events;
        _logger = logger;
    }

    public async Task<ProcessingJobOutcome> ProcessAsync(Guid applicationId, string correlationId, CancellationToken cancellationToken)
    {
        if (applicationId == Guid.Empty) throw new ArgumentException("Application ID is required.", nameof(applicationId));
        if (string.IsNullOrWhiteSpace(correlationId)) throw new ArgumentException("Correlation ID is required.", nameof(correlationId));

        var application = await _applications.GetByIdAsync(applicationId, cancellationToken)
            ?? throw new KeyNotFoundException("Processing application was not found.");

        var allDocuments = await _documents.GetByApplicationIdAsync(applicationId, cancellationToken);
        var hasPendingReplacement = allDocuments.Any(document => document.IsPendingReplacement);
        // A prior attempt may have completed assessment and status persistence but lost the job-completion acknowledgement.
        if (application.Status == TniApplicationStatus.UnderReview && !hasPendingReplacement)
            return ProcessingJobOutcome.Handled;
        if (hasPendingReplacement && application.Status is TniApplicationStatus.UnderReview or TniApplicationStatus.InformationRequested)
        {
            application.ReopenForDocumentProcessing();
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        // Latest version per type: a pending replacement is processed first and
        // becomes current automatically once verified and analysed.
        var currentDocuments = allDocuments
            .Where(document => document.IsCurrent || document.IsPendingReplacement)
            .GroupBy(document => document.DocumentType)
            .Select(group => group.OrderByDescending(document => document.IsPendingReplacement)
                .ThenByDescending(document => document.VersionNumber).First())
            .OrderBy(document => document.DocumentType)
            .ToList();

        _logger.LogInformation(
            "Application processing started. ApplicationId={ApplicationId} Status={Status} CurrentDocumentCount={DocumentCount} CorrelationId={CorrelationId}",
            applicationId, application.Status, currentDocuments.Count, correlationId);

        if (currentDocuments.Count == 0)
            throw new InvalidOperationException("No current documents are available for application processing.");

        var manualReviewDocuments = new List<TniApplicationDocument>();
        foreach (var document in currentDocuments)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (document.VerificationStatus == DocumentVerificationStatus.RequiresReview)
            {
                manualReviewDocuments.Add(document);
                continue;
            }
            if (document.VerificationStatus != DocumentVerificationStatus.Verified)
            {
                var verificationResult = await _verification.VerifyAsSystemAsync(
                    applicationId, document.Id, correlationId, cancellationToken);

                if (verificationResult is null)
                    throw new InvalidOperationException($"Verification could not load current document {document.Id}.");

                if (verificationResult.Status == DocumentVerificationStatus.RequiresReview)
                {
                    manualReviewDocuments.Add(document);
                    continue;
                }

                if (verificationResult.Status == DocumentVerificationStatus.Failed)
                    throw new InvalidOperationException($"Document verification failed for {document.Id}; retry is permitted.");

                if (verificationResult.Status == DocumentVerificationStatus.Rejected)
                    throw new InvalidOperationException($"Document verification rejected {document.Id}; it is not eligible for extraction or assessment.");

                if (!verificationResult.IsVerified)
                    throw new InvalidOperationException($"Document {document.Id} did not reach a verified state.");
            }

            // AnalyzeAsSystemAsync is idempotent for an existing extraction and enforces application/document association.
            _logger.LogInformation(
                "Application processing stage started. Stage=DocumentAnalysis ApplicationId={ApplicationId} DocumentId={DocumentId} DocumentType={DocumentType} CorrelationId={CorrelationId}",
                applicationId, document.Id, document.DocumentType, correlationId);
            var extraction = await _analysis.AnalyzeAsSystemAsync(applicationId, document.Id, correlationId, cancellationToken);
            if (extraction is null)
                throw new InvalidOperationException($"Extraction did not complete for current document {document.Id}.");

            if (document.IsPendingReplacement && document.VerificationStatus == DocumentVerificationStatus.Verified)
            {
                var previous = allDocuments.SingleOrDefault(x =>
                    x.DocumentType == document.DocumentType && x.IsCurrent && x.Id != document.Id);
                if (previous is not null)
                {
                    previous.MarkAsSuperseded(document.Id);
                    await _unitOfWork.SaveChangesAsync(cancellationToken);
                }
                document.ActivateReplacement();
                await _unitOfWork.SaveChangesAsync(cancellationToken);
                _logger.LogInformation(
                    "Replacement document auto-activated. ApplicationId={ApplicationId} DocumentId={DocumentId} DocumentType={DocumentType} Version={VersionNumber}",
                    applicationId, document.Id, document.DocumentType, document.VersionNumber);
            }
        }

        if (manualReviewDocuments.Count > 0)
        {
            var previousStatus = application.Status;
            if (application.Status == TniApplicationStatus.Submitted)
            {
                application.RequireDocumentReview();
                await _unitOfWork.SaveChangesAsync(cancellationToken);
            }
            else if (application.Status != TniApplicationStatus.DocumentReviewRequired)
            {
                throw new InvalidOperationException($"Cannot route document review from application status {application.Status}.");
            }
            if (previousStatus != TniApplicationStatus.DocumentReviewRequired)
            {
                await _events.AddAsync(TniApplicationWorkflowEvent.CreateSystemProcessingEvent(
                    applicationId, "DocumentReviewRequired", previousStatus.ToString(),
                    TniApplicationStatus.DocumentReviewRequired.ToString(), correlationId,
                    $"DocumentsAwaitingManualReview={manualReviewDocuments.Count};DocumentTypes={string.Join(",", manualReviewDocuments.Select(x => x.DocumentType))};DocumentIds={string.Join(",", manualReviewDocuments.Select(x => x.Id))}"), cancellationToken);
            }
            return ProcessingJobOutcome.Handled;
        }

        _logger.LogInformation(
            "Application processing stage started. Stage=Assessment ApplicationId={ApplicationId} CorrelationId={CorrelationId}",
            applicationId, correlationId);
        var assessment = await _assessment.AssessAsSystemAsync(applicationId, correlationId, cancellationToken);
        _logger.LogInformation(
            "Application assessment returned. ApplicationId={ApplicationId} DocumentsAnalyzed={DocumentsAnalyzed} DocumentsMissing={DocumentsMissing} RequiresManualReview={RequiresManualReview} CorrelationId={CorrelationId}",
            applicationId, assessment.DocumentsAnalyzed, assessment.DocumentsMissing, assessment.RequiresManualReview, correlationId);
        if (assessment.DocumentsMissing > 0)
            throw new InvalidOperationException($"Assessment is incomplete: {assessment.DocumentsMissing} required document(s) are missing or not normalized.");

        await _events.AddAsync(TniApplicationWorkflowEvent.CreateSystemProcessingEvent(
            applicationId, "AssessmentCompleted", application.Status.ToString(), application.Status.ToString(),
            correlationId, $"DocumentsAnalyzed={assessment.DocumentsAnalyzed};RequiresManualReview={assessment.RequiresManualReview}"), cancellationToken);

        var fromStatus = application.Status;
        switch (application.Status)
        {
            case TniApplicationStatus.Submitted:
                application.StartReview();
                break;
            case TniApplicationStatus.DocumentReviewRequired:
                application.CompleteDocumentReview();
                break;
            case TniApplicationStatus.UnderReview:
                return ProcessingJobOutcome.Handled;
            default:
                throw new InvalidOperationException($"Application status {application.Status} cannot enter HR review through processing.");
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        _logger.LogInformation(
            "Application status persisted. ApplicationId={ApplicationId} FromStatus={FromStatus} ToStatus={ToStatus} CorrelationId={CorrelationId}",
            applicationId, fromStatus, TniApplicationStatus.UnderReview, correlationId);
        await _events.AddAsync(TniApplicationWorkflowEvent.CreateSystemProcessingEvent(
            applicationId, "UnderReview", fromStatus.ToString(), TniApplicationStatus.UnderReview.ToString(),
            correlationId, "Document verification, extraction and assessment completed."), cancellationToken);

        _logger.LogInformation("Application {ApplicationId} completed system processing. ActorRole=System CorrelationId={CorrelationId}", applicationId, correlationId);
        return ProcessingJobOutcome.Handled;
    }
}
