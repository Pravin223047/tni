using System.Text.Json;
using MediatR;
using TNI.Application.Abstractions.Identity;
using TNI.Application.Abstractions.Persistence;
using TNI.Application.Features.Assessment.Models;
using TNI.Application.Features.Applications.Queries.Shared;
using TNI.Domain.Enums;

namespace TNI.Application.Features.Applications.Queries.GetEmployeeReviewStatus;

public sealed class GetEmployeeReviewStatusQueryHandler(
    ICurrentEmployeeService currentEmployee,
    ITniApplicationRepository applications,
    ITniApplicationDocumentRepository documents,
    ITniDocumentExtractionRepository extractions,
    ITniApplicationAssessmentRepository assessments,
    ITniReportDispatchJobRepository dispatchJobs,
    ITniReportGenerationRepository generations,
    ITniApplicationReportRepository reports,
    ITniReportEmailDeliveryRepository deliveries,
    ITniApplicationProcessingJobRepository processingJobs,
    ITniApplicationWorkflowEventWriter workflowEvents)
    : IRequestHandler<GetEmployeeReviewStatusQuery, EmployeeReviewStatus?>
{
    private static readonly JsonSerializerOptions JsonOptions = AssessmentJsonSerializerOptions.Create();

    public async Task<EmployeeReviewStatus?> Handle(GetEmployeeReviewStatusQuery request, CancellationToken cancellationToken)
    {
        if (request.ApplicationId == Guid.Empty) return null;
        var employee = await currentEmployee.GetCurrentEmployeeAsync(cancellationToken);
        var application = await applications.GetByIdAsync(request.ApplicationId, cancellationToken);
        if (application is null || application.EmployeeUserId != employee.UserId) return null;

        var documentEntities = await documents.GetByApplicationIdAsync(request.ApplicationId, cancellationToken);
        var currentDocuments = ApplicationDocumentSelection.SelectVisible(documentEntities).ToArray();
        var documentStatuses = new List<EmployeeDocumentStatus>(currentDocuments.Length);
        foreach (var document in currentDocuments)
        {
            var extraction = await extractions.GetLatestByDocumentIdAsync(document.Id, cancellationToken);
            var analysed = extraction is not null;
            var unlocked = document.VerificationStatus is DocumentVerificationStatus.Rejected or DocumentVerificationStatus.Failed || document.IsReplacementUnlocked;
            var reason = document.VerificationStatus switch
            {
                DocumentVerificationStatus.Rejected => $"This document is invalid: {document.VerificationNotes ?? "HR/AI could not accept it."} Only this document is unlocked — please replace only this document.",
                DocumentVerificationStatus.Failed => "Automatic analysis could not complete for this document yet. It will retry automatically; HR can re-run analysis or verify it manually. Only this document is unlocked for replacement.",
                DocumentVerificationStatus.RequiresReview => $"HR manual verification is required for this document. {document.VerificationNotes ?? string.Empty} Assessment waits until all documents are analysed.".Trim(),
                _ when !analysed => "Analysis is pending or retrying automatically. Assessment waits until all documents are analysed.",
                _ => null
            };
            var verificationPercent = document.VerificationStatus switch
            {
                DocumentVerificationStatus.Verified => 100,
                DocumentVerificationStatus.RequiresReview => 50,
                DocumentVerificationStatus.Processing => 50,
                DocumentVerificationStatus.Rejected => 100,
                DocumentVerificationStatus.Failed => 25,
                _ => 10
            };
            var analysisPercent = analysed ? 100 :
                document.AnalysisLeaseExpiresAtUtc is { } lease && lease > DateTime.UtcNow ? 50 :
                document.VerificationStatus == DocumentVerificationStatus.Failed ? 25 : 0;
            var overallPercent = (verificationPercent + analysisPercent) / 2;
            var progressStage = analysed && document.VerificationStatus == DocumentVerificationStatus.Verified ? "Complete" :
                analysisPercent == 50 ? "Analysis running" :
                document.VerificationStatus == DocumentVerificationStatus.Processing ? "Verification running" :
                document.VerificationStatus == DocumentVerificationStatus.RequiresReview ? "Waiting for HR verification" :
                document.VerificationStatus == DocumentVerificationStatus.Rejected ? "Invalid — replacement unlocked" :
                document.VerificationStatus == DocumentVerificationStatus.Failed ? "Retrying automatically" : "Uploaded — queued";
            documentStatuses.Add(new EmployeeDocumentStatus(
                document.Id,
                (int)document.DocumentType,
                document.OriginalFileName,
                document.VerificationStatus.ToString(),
                analysed,
                reason,
                unlocked,
                verificationPercent,
                analysisPercent,
                overallPercent,
                100 - overallPercent,
                progressStage));
        }

        var assessmentHistory = await assessments.GetHistoryAsync(request.ApplicationId, cancellationToken);
        var latestAssessment = assessmentHistory.OrderByDescending(x => x.AssessedAt).FirstOrDefault();
        ApplicationAssessmentResult? assessmentResult = null;
        if (latestAssessment is not null)
        {
            try { assessmentResult = JsonSerializer.Deserialize<ApplicationAssessmentResult>(latestAssessment.AssessmentJson, JsonOptions); }
            catch (JsonException) { assessmentResult = null; }
        }

        var generationStates = new List<string>();
        string dispatchStatus = "NotQueued";
        var dispatchAttemptCount = 0;
        DateTimeOffset? dispatchNextAttemptAtUtc = null;
        string? dispatchLastErrorCode = null;
        DateTimeOffset? dispatchUpdatedAtUtc = null;
        string employeeMailStatus = "Pending";
        string hrMailStatus = "Pending";
        DateTimeOffset? employeeSentAt = null;
        DateTimeOffset? hrSentAt = null;
        if (latestAssessment is not null)
        {
            var job = await dispatchJobs.GetByAssessmentIdAsync(latestAssessment.Id, cancellationToken);
            dispatchStatus = job?.Status.ToString() ?? "NotQueued";
            dispatchAttemptCount = job?.AttemptCount ?? 0;
            dispatchNextAttemptAtUtc = job is null || job.Status is TniReportDispatchStatus.Completed or TniReportDispatchStatus.Processing ||
                job.NextAttemptAtUtc == DateTime.MaxValue ? null :
                new DateTimeOffset(DateTime.SpecifyKind(job.NextAttemptAtUtc, DateTimeKind.Utc));
            dispatchLastErrorCode = job?.LastErrorCode;
            dispatchUpdatedAtUtc = job is null ? null :
                new DateTimeOffset(DateTime.SpecifyKind(job.UpdatedAtUtc, DateTimeKind.Utc));
            foreach (var type in Enum.GetValues<TniReportType>())
            {
                var generation = await generations.GetAsync(latestAssessment.Id, type, cancellationToken);
                generationStates.Add(generation?.Status.ToString() ?? "Pending");
            }
            var reportRows = await reports.GetByAssessmentIdAsync(latestAssessment.Id, cancellationToken);
            foreach (var report in reportRows)
            {
                var reportDeliveries = await deliveries.GetByReportIdAsync(report.Id, cancellationToken);
                foreach (var delivery in reportDeliveries)
                {
                    // Worst status wins: a later Sent row must never hide a
                    // Failed/pending delivery for the same audience.
                    if (delivery.ReportType == TniReportType.Employee)
                    {
                        employeeMailStatus = WorstStatus(employeeMailStatus, delivery.Status.ToString(), employeeSentAt is not null);
                        if (delivery.Status == TniReportEmailDeliveryStatus.Sent && delivery.SentAtUtc.HasValue) employeeSentAt = new DateTimeOffset(DateTime.SpecifyKind(delivery.SentAtUtc.Value, DateTimeKind.Utc));
                        if (employeeMailStatus != "Sent") employeeSentAt = null;
                    }
                    else if (delivery.ReportType == TniReportType.HR)
                    {
                        hrMailStatus = WorstStatus(hrMailStatus, delivery.Status.ToString(), hrSentAt is not null);
                        if (delivery.Status == TniReportEmailDeliveryStatus.Sent && delivery.SentAtUtc.HasValue) hrSentAt = new DateTimeOffset(DateTime.SpecifyKind(delivery.SentAtUtc.Value, DateTimeKind.Utc));
                        if (hrMailStatus != "Sent") hrSentAt = null;
                    }
                }
            }
        }

        var reportStatus = generationStates.Count == 0 ? "NotStarted" :
            generationStates.All(x => x == "Completed") ? "Completed" :
            generationStates.Any(x => x == "Failed") ? "Failed" :
            generationStates.Any(x => x == "Processing") ? "Processing" : "Pending";
        var submissionStatus = currentDocuments.Length == 0 ? "DocumentsRequired" :
            currentDocuments.Length < 4 ? "DocumentsIncomplete" :
            currentDocuments.All(x => x.VerificationStatus == DocumentVerificationStatus.Verified) ? "DocumentsVerified" :
            "DocumentsUploaded";

        var applicationStatusLabel = application.Status.GetEmployeeLabel();

        static string WorstStatus(string current, string next, bool currentWasSent)
        {
            static int Rank(string value) => value switch
            {
                "Failed" => 4, "Processing" => 3, "Pending" => 2, "Sent" => 1, _ => 0
            };
            if (!currentWasSent && current == "Pending" && next == "Sent") return "Sent";
            return Rank(next) >= Rank(current) ? next : current;
        }

        var processingJob = await processingJobs.GetLatestByApplicationIdAsync(request.ApplicationId, cancellationToken);
        var analysedCount = documentStatuses.Count(x => x.IsAnalyzed);
        var derivedPercent = documentStatuses.Count == 0 ? 0 : 10 + (int)Math.Round(60d * analysedCount / documentStatuses.Count);
        var percent = Math.Max(processingJob?.ProgressPercent ?? 0, derivedPercent);
        if (latestAssessment is not null) percent = Math.Max(percent, 90);
        if (reportStatus == "Completed") percent = Math.Max(percent, 95);
        else if (reportStatus == "Processing") percent = Math.Max(percent, 92);
        if (employeeMailStatus == "Sent") percent = Math.Max(percent, 98);
        if (employeeMailStatus == "Sent" && hrMailStatus == "Sent" && reportStatus == "Completed") percent = 100;
        percent = Math.Clamp(percent, 0, 100);
        var stage = percent == 100 ? "Complete" :
            latestAssessment is not null && percent >= 92 ? processingJob?.ProgressStage ?? "ReportAndMail" :
            processingJob?.ProgressStage ?? (latestAssessment is not null ? "ReportAndMail" : "AnalysingDocuments");
        var message = percent == 100 ? "Processing complete. Mail Sent." :
            latestAssessment is not null && (employeeMailStatus != "Sent" || hrMailStatus != "Sent") ?
                (dispatchStatus == "Failed"
                    ? "Report or mail delivery will retry automatically in the background. HR can also resend email."
                    : "Assessment complete. PDF report and mail processing continue in the background; you can leave or close this page.") :
            processingJob?.ProgressMessage ??
            $"{analysedCount} of {documentStatuses.Count} documents analysed. Assessment waits until all documents are analysed. Processing continues on the server if you leave or close this page.";
        var mailDiagnostic = percent == 100 || (employeeMailStatus == "Sent" && hrMailStatus == "Sent") ? null :
            latestAssessment is null ? "Assessment pending; report mail is not queued yet." :
            dispatchStatus == "NotQueued" ? "Assessment complete but report/mail dispatch is not queued. Use Refresh status or ask HR to resend email." :
            dispatchStatus == "Failed" ? $"Mail dispatch failed ({dispatchLastErrorCode ?? "unknown error"}), attempt {dispatchAttemptCount}. It retries automatically; Refresh status/HR Resend requeues it now." :
            dispatchStatus == "Processing" ? $"Mail dispatch is processing, attempt {dispatchAttemptCount}. If it stays here, Refresh status/HR Resend safely recovers a stale worker lease." :
            dispatchStatus == "Pending" ? $"Mail dispatch is queued, attempt {dispatchAttemptCount}, next attempt {dispatchNextAttemptAtUtc:yyyy-MM-dd HH:mm} UTC. Refresh status/HR Resend requeues it now." :
            $"Mail dispatch status: {dispatchStatus}, attempt {dispatchAttemptCount}.";
        if (latestAssessment is not null && percent < 100 && dispatchStatus == "Failed")
            message = mailDiagnostic;

        // HR-verification/replacement waiting is a human-wait state, not
        // active analysis/assessment: show clear status, never a %.
        var hrDocs = documentStatuses.Where(x => x.VerificationStatus == "RequiresReview").ToArray();
        var invalidDocs = documentStatuses.Where(x => x.VerificationStatus == "Rejected").ToArray();
        // Even when an older assessment exists, a document now awaiting
        // HR verification or replacement makes that assessment stale.
        var hrVerificationRequired = hrDocs.Length > 0 || invalidDocs.Length > 0 ||
            application.Status == TniApplicationStatus.DocumentReviewRequired;
        var showPercent = !hrVerificationRequired;
        var hrEmailStatus = "NotRequired";
        // Always expose when the HR-verification email was sent so the
        // workspace timeline can show "HR verification required — Mail
        // Sent" even if its separate timeline fetch raced the worker.
        var sent = await workflowEvents.GetLatestAsync(request.ApplicationId, "HrVerificationEmailSent", cancellationToken);
        DateTimeOffset? hrVerificationEmailSentAtUtc = sent is null ? null :
            new DateTimeOffset(DateTime.SpecifyKind(sent.OccurredAtUtc, DateTimeKind.Utc));
        if (hrVerificationRequired)
        {
            var failed = await workflowEvents.GetLatestAsync(request.ApplicationId, "HrVerificationEmailFailed", cancellationToken);
            hrEmailStatus = sent is not null && (failed is null || sent.OccurredAtUtc >= failed.OccurredAtUtc) ? "Sent" :
                failed is not null ? "Failed" : "Pending";
            percent = 0;
            stage = hrDocs.Length > 0 ? "WaitingForHrVerification" : "WaitingForReplacement";
            message = hrDocs.Length > 0
                ? $"HR verification required for {hrDocs.Length} document(s). No action is needed from you for HR verification" +
                  (invalidDocs.Length > 0 ? $"; replace only the {invalidDocs.Length} invalid document(s)." : ".") +
                  " Assessment starts automatically after HR verifies the documents and analysis completes."
                : $"Replacement required for {invalidDocs.Length} invalid document(s). Replace only those document(s); assessment starts automatically after analysis completes.";
            mailDiagnostic = hrEmailStatus switch
            {
                "Sent" => null,
                "Failed" => "HR verification required email could not be sent yet and will retry automatically. Use Refresh status to retry now; HR can also resend.",
                _ => "HR verification required email is pending. Use Refresh status to send/retry it now."
            };
            if (hrEmailStatus == "Sent") employeeMailStatus = "Sent";
        }
        return new EmployeeReviewStatus(request.ApplicationId, submissionStatus, documentStatuses,
            assessmentResult, reportStatus, dispatchStatus, employeeMailStatus, employeeSentAt,
            hrMailStatus, hrSentAt, false, request.TraceId, application.Status.ToString(), applicationStatusLabel,
            percent, stage, message, processingJob?.AttemptCount ?? 0, processingJob?.MaxAttempts ?? 0,
            processingJob is null ? null : new DateTimeOffset(DateTime.SpecifyKind(processingJob.NextAttemptAtUtc, DateTimeKind.Utc)),
            dispatchAttemptCount, dispatchNextAttemptAtUtc, dispatchLastErrorCode, dispatchUpdatedAtUtc, mailDiagnostic,
            showPercent, hrVerificationRequired, hrEmailStatus, hrVerificationEmailSentAtUtc);
    }
}
