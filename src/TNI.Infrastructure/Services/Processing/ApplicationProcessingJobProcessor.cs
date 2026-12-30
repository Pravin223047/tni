using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using TNI.Application.Abstractions.Email;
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
    private readonly ITniApplicationProcessingJobRepository _jobs;
    private readonly IReportEmailRecipientProvider _recipients;
    private readonly IEmailSender _email;
    private readonly IEmailTemplateRenderer _templates;

    public ApplicationProcessingJobProcessor(
        ITniApplicationRepository applications,
        ITniApplicationDocumentRepository documents,
        ISystemDocumentVerificationService verification,
        ISystemDocumentAnalysisService analysis,
        ISystemApplicationAssessmentService assessment,
        IUnitOfWork unitOfWork,
        ITniApplicationWorkflowEventWriter events,
        ILogger<ApplicationProcessingJobProcessor> logger,
        ITniApplicationProcessingJobRepository jobs,
        IReportEmailRecipientProvider recipients,
        IEmailSender email,
        IEmailTemplateRenderer templates)
    {
        _applications = applications;
        _documents = documents;
        _verification = verification;
        _analysis = analysis;
        _assessment = assessment;
        _unitOfWork = unitOfWork;
        _events = events;
        _logger = logger;
        _jobs = jobs;
        _recipients = recipients;
        _email = email;
        _templates = templates;
    }

    public async Task<ProcessingJobOutcome> ProcessAsync(Guid applicationId, Guid jobId, Guid leaseToken, string correlationId, CancellationToken cancellationToken)
    {
        if (applicationId == Guid.Empty) throw new ArgumentException("Application ID is required.", nameof(applicationId));
        if (string.IsNullOrWhiteSpace(correlationId)) throw new ArgumentException("Correlation ID is required.", nameof(correlationId));

        var application = await _applications.GetByIdAsync(applicationId, cancellationToken)
            ?? throw new KeyNotFoundException("Processing application was not found.");

        var allDocuments = await _documents.GetByApplicationIdForUpdateAsync(applicationId, cancellationToken);
        var hasPendingReplacement = allDocuments.Any(document => document.IsPendingReplacement);
        // Closed/draft claims are terminal for background processing, even if
        // a job was queued before the decision. Never activate replacements,
        // reassess, or send mail for them.
        if (application.Status is TniApplicationStatus.Approved or TniApplicationStatus.Rejected
            or TniApplicationStatus.Draft)
            return ProcessingJobOutcome.Handled;
        // A prior attempt may have completed assessment and status persistence but lost the job-completion acknowledgement.
        if (application.Status == TniApplicationStatus.UnderReview && !hasPendingReplacement)
            return ProcessingJobOutcome.Handled;
        if (application.Status == TniApplicationStatus.InformationRequested && !hasPendingReplacement)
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

        await ReportProgressAsync(jobId, leaseToken, 10, "VerifyingDocuments",
            "Verifying and analysing documents in the background. You can leave this page; processing continues on the server.", cancellationToken);
        var manualReviewDocuments = new List<TniApplicationDocument>();
        var invalidDocuments = new List<(TniApplicationDocument Document, string Reason)>();
        var retryableFailures = new List<(TniApplicationDocument Document, string Reason)>();
        var analysedCount = 0;
        for (var index = 0; index < currentDocuments.Count; index++)
        {
            var document = currentDocuments[index];
            cancellationToken.ThrowIfCancellationRequested();
            var beforePercent = 10 + (int)Math.Round(60d * index / Math.Max(1, currentDocuments.Count));
            var afterPercent = 10 + (int)Math.Round(60d * (index + 1) / Math.Max(1, currentDocuments.Count));
            await ReportProgressAsync(jobId, leaseToken, beforePercent, "AnalysingDocuments",
                $"Processing document {index + 1} of {currentDocuments.Count}. Assessment waits until all documents are analysed.", cancellationToken);
            try
            {
                if (document.VerificationStatus == DocumentVerificationStatus.RequiresReview)
                {
                    manualReviewDocuments.Add(document);
                    continue;
                }
                if (document.VerificationStatus == DocumentVerificationStatus.Rejected)
                {
                    invalidDocuments.Add((document, document.VerificationNotes ?? "This document was found invalid."));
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
                    if (verificationResult.Status == DocumentVerificationStatus.Rejected)
                    {
                        invalidDocuments.Add((document, verificationResult.Notes ?? "This document was found invalid."));
                        continue;
                    }
                    if (verificationResult.Status == DocumentVerificationStatus.Failed)
                        throw new InvalidOperationException($"Document verification failed for {document.Id}; retry is permitted.");
                    if (!verificationResult.IsVerified)
                        throw new InvalidOperationException($"Document {document.Id} did not reach a verified state.");
                }

                _logger.LogInformation(
                    "Application processing stage started. Stage=DocumentAnalysis ApplicationId={ApplicationId} DocumentId={DocumentId} DocumentType={DocumentType} CorrelationId={CorrelationId}",
                    applicationId, document.Id, document.DocumentType, correlationId);
                var extraction = await _analysis.AnalyzeAsSystemAsync(applicationId, document.Id, correlationId, cancellationToken);
                if (extraction is null)
                    throw new InvalidOperationException($"Extraction did not complete for current document {document.Id}.");
                analysedCount++;

                if (document.IsPendingReplacement && document.VerificationStatus == DocumentVerificationStatus.Verified)
                {
                    // Supersede every legacy duplicate current row first and
                    // save, releasing the unique current-document index,
                    // then activate the replacement — both inside one
                    // transaction so the card can never show v1 current and
                    // verified v2 pending after activation.
                    await _unitOfWork.ExecuteInTransactionAsync(async token =>
                    {
                        foreach (var previous in allDocuments.Where(x =>
                            x.DocumentType == document.DocumentType && x.IsCurrent && x.Id != document.Id))
                            previous.MarkAsSuperseded(document.Id);
                        await _unitOfWork.SaveChangesAsync(token);
                        document.ActivateReplacement();
                        await _unitOfWork.SaveChangesAsync(token);
                    }, cancellationToken);
                    await _events.AddAsync(TniApplicationWorkflowEvent.CreateSystemProcessingEvent(
                        applicationId, "DocumentReplacementActivated", application.Status.ToString(),
                        application.Status.ToString(), correlationId,
                        $"{document.DocumentType} version {document.VersionNumber} is now the current document."),
                        cancellationToken);
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception exception)
            {
                // One document failing must not stop the others.
                _logger.LogError(exception,
                    "Document processing failed; continuing other documents. ApplicationId={ApplicationId} DocumentId={DocumentId} DocumentType={DocumentType}",
                    applicationId, document.Id, document.DocumentType);
                retryableFailures.Add((document, "Automatic analysis could not complete for this document yet. It will retry automatically; HR can also re-run analysis or verify it manually."));
            }
            finally
            {
                await ReportProgressAsync(jobId, leaseToken, afterPercent, "AnalysingDocuments",
                    $"{analysedCount} of {currentDocuments.Count} documents analysed. Assessment waits until all documents are analysed.", cancellationToken);
            }
        }

        if (retryableFailures.Count > 0)
        {
            _logger.LogWarning(
                "Claim workflow stage. Stage=AutoRetryScheduled ApplicationId={ApplicationId} RetryableFailureCount={RetryableFailureCount} AnalysedCount={AnalysedCount} CorrelationId={CorrelationId}",
                applicationId, retryableFailures.Count, analysedCount, correlationId);
            await ReportProgressAsync(jobId, leaseToken, 70, "AutoRetryScheduled",
                $"{analysedCount} of {currentDocuments.Count} documents analysed. {retryableFailures.Count} document(s) will retry automatically; other documents are complete and assessment is waiting.", cancellationToken);
            throw new InvalidOperationException(
                $"Document processing incomplete for {retryableFailures.Count} document(s); retry is permitted. Others continued.");
        }

        if (manualReviewDocuments.Count > 0 || invalidDocuments.Count > 0)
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
            var reasons = manualReviewDocuments.Select(x => $"{DocumentTypeName(x.DocumentType)}: HR manual verification is required.")
                .Concat(invalidDocuments.Select(x => $"{DocumentTypeName(x.Document.DocumentType)}: {x.Reason} Only this document is unlocked for replacement."))
                .ToArray();
            var waitingStage = manualReviewDocuments.Count > 0 ? "WaitingForHrVerification" : "WaitingForReplacement";
            var waitingMessage = manualReviewDocuments.Count > 0
                ? $"HR verification required for {manualReviewDocuments.Count} document(s). No action is needed from you for HR verification" +
                  (invalidDocuments.Count > 0 ? $"; replace only the {invalidDocuments.Count} invalid document(s)." : ".") +
                  " Assessment starts automatically after HR verifies the documents and analysis completes."
                : $"Replacement required for {invalidDocuments.Count} invalid document(s). Replace only those document(s); assessment starts automatically after analysis completes.";
            await ReportProgressAsync(jobId, leaseToken, 70, waitingStage, waitingMessage, cancellationToken);
            var notificationKey = NotificationKey(manualReviewDocuments, invalidDocuments);
            if (!await _events.ExistsAsync(applicationId, "DocumentReviewRequired", notificationKey, cancellationToken))
            {
                await _events.AddAsync(TniApplicationWorkflowEvent.CreateSystemProcessingEvent(
                    applicationId, "DocumentReviewRequired", previousStatus.ToString(),
                    TniApplicationStatus.DocumentReviewRequired.ToString(), correlationId,
                    $"NotificationKey={notificationKey}; Documents={string.Join(",", manualReviewDocuments.Select(x => $"{x.Id:D}:{x.DocumentType}").Concat(invalidDocuments.Select(x => $"{x.Document.Id:D}:{x.Document.DocumentType}")))}; {string.Join(" ", reasons)}"), cancellationToken);
            }
            _logger.LogInformation(
                "Claim workflow stage. Stage={Stage} ApplicationId={ApplicationId} ApplicationNumber={ApplicationNumber} ManualReviewCount={ManualReviewCount} InvalidCount={InvalidCount} AnalysedCount={AnalysedCount} CorrelationId={CorrelationId}",
                waitingStage, applicationId, application.ApplicationNumber, manualReviewDocuments.Count,
                invalidDocuments.Count, analysedCount, correlationId);
            await SendHrVerificationEmailOnceAsync(application, manualReviewDocuments, invalidDocuments, reasons,
                notificationKey, correlationId, cancellationToken);
            return ProcessingJobOutcome.Handled;
        }

        await ReportProgressAsync(jobId, leaseToken, 80, "Assessment",
            "All documents analysed. Assessment is running in the background.", cancellationToken);
        _logger.LogInformation(
            "Application processing stage started. Stage=Assessment ApplicationId={ApplicationId} CorrelationId={CorrelationId}",
            applicationId, correlationId);
        var assessment = await _assessment.AssessAsSystemAsync(applicationId, correlationId, cancellationToken);
        _logger.LogInformation(
            "Application assessment returned. ApplicationId={ApplicationId} DocumentsAnalyzed={DocumentsAnalyzed} DocumentsMissing={DocumentsMissing} RequiresManualReview={RequiresManualReview} CorrelationId={CorrelationId}",
            applicationId, assessment.DocumentsAnalyzed, assessment.DocumentsMissing, assessment.RequiresManualReview, correlationId);
        if (assessment.DocumentsMissing > 0)
            throw new InvalidOperationException($"Assessment is incomplete: {assessment.DocumentsMissing} required document(s) are missing or not normalized.");

        var assessmentEventKey = $"AssessmentKey={assessment.AssessmentId}";
        if (!await _events.ExistsAsync(applicationId, "AssessmentCompleted", assessmentEventKey, cancellationToken))
            await _events.AddAsync(TniApplicationWorkflowEvent.CreateSystemProcessingEvent(
                applicationId, "AssessmentCompleted", application.Status.ToString(), application.Status.ToString(),
                correlationId, $"{assessmentEventKey}; Assessment completed for {assessment.DocumentsAnalyzed} document(s)."), cancellationToken);

        await ReportProgressAsync(jobId, leaseToken, 90, "AssessmentComplete",
            "Documents and assessment complete. Report and mail processing continue in the background.", cancellationToken);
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


    private static string DocumentTypeName(TniDocumentType type) => type switch
    {
        TniDocumentType.SponsorshipApprovalLetter => "Sponsorship approval letter",
        TniDocumentType.BankStatement => "Bank statement",
        TniDocumentType.ExamPaymentReceipt => "Exam payment receipt",
        TniDocumentType.ExamCertificate => "Exam certificate",
        _ => "Document"
    };

    private async Task SendHrVerificationEmailOnceAsync(TniApplication application,
        IReadOnlyList<TniApplicationDocument> manual, IReadOnlyList<(TniApplicationDocument Document, string Reason)> invalid,
        IReadOnlyList<string> reasons, string notificationKey, string correlationId, CancellationToken ct)
    {
        if (await _events.ExistsAsync(application.Id, "HrVerificationEmailSent", notificationKey, ct))
        {
            _logger.LogDebug("HR verification email already sent; not resending. ApplicationId={ApplicationId} NotificationKey={NotificationKey}",
                application.Id, notificationKey);
            return;
        }
        try
        {
            var recipient = await _recipients.GetEmployeeRecipientAsync(application.Id, ct);
            if (!recipient.IsEligible || string.IsNullOrWhiteSpace(recipient.Email))
                throw new InvalidOperationException("Employee email recipient is unavailable for HR verification notification.");
            var details = new List<string>
            {
                $"Application ID: {application.ApplicationNumber}",
                $"Certification: {application.CertificationName} ({application.ExamCode})"
            };
            details.AddRange(reasons);
            details.Add(manual.Count > 0
                ? "No action is needed from you for HR verification. HR will verify the document(s) manually."
                : "Please replace only the invalid document(s) listed above.");
            if (manual.Count > 0 && invalid.Count > 0)
                details.Add("Replace only the invalid document(s); verified/HR-review documents stay locked.");
            details.Add("Assessment will start automatically after HR verification and document analysis complete. You will receive the assessment/report email after that.");
            details.Add("You can check the current status anytime in TNI Intelligence.");
            await _email.SendClaimStatusEmailAsync(recipient.Email,
                $"HR verification required — {application.CertificationName} ({application.ExamCode})",
                "Your document needs HR verification",
                "Automated verification could not complete for the document(s) below, so HR manual verification is required. This is not a rejection and not a final decision.",
                details, _templates.PublicUrl($"/applications/{application.Id}"), ct);
            await _events.AddAsync(TniApplicationWorkflowEvent.CreateSystemProcessingEvent(
                application.Id, "HrVerificationEmailSent", TniApplicationStatus.DocumentReviewRequired.ToString(),
                TniApplicationStatus.DocumentReviewRequired.ToString(), correlationId,
                $"NotificationKey={notificationKey};MailStatus=Mail Sent;DocumentsAwaitingManualReview={manual.Count};InvalidDocuments={invalid.Count}"), ct);
            _logger.LogInformation("HR verification email sent. ApplicationId={ApplicationId} NotificationKey={NotificationKey} MailStatus={MailStatus}",
                application.Id, notificationKey, "Mail Sent");
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            _logger.LogError(ex, "HR verification email failed; processing will retry. ApplicationId={ApplicationId} NotificationKey={NotificationKey} ErrorCode={ErrorCode}",
                application.Id, notificationKey, ex.GetType().Name);
            try
            {
                await _events.AddAsync(TniApplicationWorkflowEvent.CreateSystemProcessingEvent(
                    application.Id, "HrVerificationEmailFailed", TniApplicationStatus.DocumentReviewRequired.ToString(),
                    TniApplicationStatus.DocumentReviewRequired.ToString(), correlationId,
                    $"NotificationKey={notificationKey};ErrorCode={ex.GetType().Name};Retry=Automatic"), CancellationToken.None);
            }
            catch (Exception eventEx) { _logger.LogError(eventEx, "Could not persist HR verification email failure. ApplicationId={ApplicationId}", application.Id); }
            throw new InvalidOperationException("HR verification email could not be sent yet; retry is permitted.", ex);
        }
    }

    private static string NotificationKey(IReadOnlyList<TniApplicationDocument> manual,
        IReadOnlyList<(TniApplicationDocument Document, string Reason)> invalid)
    {
        var raw = string.Join("|", manual.Select(x => $"M:{x.Id:N}:v{x.VersionNumber}")
            .Concat(invalid.Select(x => $"I:{x.Document.Id:N}:v{x.Document.VersionNumber}")).OrderBy(x => x));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)))[..24];
    }

    private async Task ReportProgressAsync(Guid jobId, Guid leaseToken, int percent, string stage, string message, CancellationToken ct)
    {
        try { await _jobs.UpdateProgressAsync(jobId, leaseToken, percent, stage, message, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        { _logger.LogWarning("Could not persist claim processing progress. JobId={JobId} Percent={Percent}", jobId, percent); }
    }
}
