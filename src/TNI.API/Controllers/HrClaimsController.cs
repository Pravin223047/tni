using System.Security.Claims;
using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TNI.Domain.Entities;
using TNI.Domain.Enums;
using TNI.Infrastructure.Identity;
using TNI.Infrastructure.Persistence.Context;
using TNI.Application.Abstractions.Storage;
using TNI.Application.Features.DocumentVerification;
using TNI.Application.Features.DocumentIntelligence;
using TNI.Application.Features.DocumentIntelligence.Commands.AnalyzeApplicationDocument;
using TNI.Application.Abstractions.Processing;
using TNI.Application.Abstractions.Persistence;

namespace TNI.API.Controllers;

[ApiController]
[Route("api/hr/claims")]
[Authorize(Policy = TNI.Domain.Policies.TniAdminPolicy.HrAccessPolicy)]
public sealed class HrClaimsController : ControllerBase
{
    private readonly TNIIntelligenceDbContext _db;
    private readonly IDocumentStorageService _storage;
    private readonly ISystemDocumentVerificationService _verification;
    private readonly ISystemDocumentAnalysisService _analysis;
    private readonly IApplicationProcessingEnqueuer _processingEnqueuer;
    private readonly ITniReportDispatchJobRepository _dispatchJobs;
    private readonly ILogger<HrClaimsController> _logger;
    private readonly IConfiguration _configuration;
    public HrClaimsController(TNIIntelligenceDbContext db, IDocumentStorageService storage,
        ISystemDocumentVerificationService verification, ISystemDocumentAnalysisService analysis,
        IApplicationProcessingEnqueuer processingEnqueuer, ILogger<HrClaimsController> logger,
        ITniReportDispatchJobRepository dispatchJobs, IConfiguration configuration)
    { _db = db; _storage = storage; _verification = verification; _analysis = analysis;
      _processingEnqueuer = processingEnqueuer; _logger = logger; _dispatchJobs = dispatchJobs;
      _configuration = configuration; }

    // Exact Admin acts with full-application access; audit/timeline
    // entries name the real actor role instead of claiming HRReviewer.
    private string ActorRole => TNI.Domain.Policies.TniAdminPolicy.IsExactAdmin(User)
        ? "Administrator" : "HRReviewer";

    public sealed record DecisionRequest(decimal? HrApprovedAmount, string? Remarks, string? Reason,
        string? Disposition, string? ExpectedRowVersion);
    public sealed record QueueItem(Guid ApplicationId, string ApplicationNumber, string EmployeeName,
        string EmployeeId, string CertificationName, string Provider, string? ExamCode, string? ApprovalReference, decimal ClaimedAmount, decimal? EligibleAmount,
        string Status, string StatusLabel, DateTime SubmittedAtUtc, int DocumentCount, int RequiredDocumentCount,
        string AssessmentSummary, string EmailStatus, string RowVersion);
    public sealed record PageResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);
    public sealed record ManualDocumentReviewRequest(bool Verified, string Notes);
    public sealed record UnlockDocumentRequest(string Reason);
    public sealed record OverrideFindingRequest(string FindingKey, string Label, string Reason);

    [HttpGet]
    public async Task<IActionResult> Queue([FromQuery] string? search, [FromQuery] string? status,
        [FromQuery] string? sort = "submitted", [FromQuery] string? direction = "desc",
        [FromQuery] int page = 1, [FromQuery] int pageSize = 5, CancellationToken ct = default)
    {
        page = Math.Clamp(page, 1, 10000); pageSize = Math.Clamp(pageSize, 5, 100);
        if (search is { Length: > 200 }) search = search[..200];
        var query = from a in _db.TniApplications.AsNoTracking()
                    join u in _db.Users.AsNoTracking() on a.EmployeeUserId equals u.Id
                    select new { a, u };
        if (!string.IsNullOrWhiteSpace(search))
        {
            // Partial + multi-word matching across fields (was exact
            // Application ID / approval reference only, so partial IDs
            // and name + exam-code terms found nothing).
            foreach (var token in search.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(6))
            {
                var term = token;
                var compact = term.Replace("-", "").Replace("_", "");
                var isApplicationId = Guid.TryParse(term, out var applicationId);
                // Match the visible status label too: "Closed" must
                // find Approved — Closed / Rejected — Closed, whose
                // enum names never contain that word.
                var statuses = Enum.GetValues<TniApplicationStatus>()
                    .Where(st => st.MatchesSearchToken(term))
                    .ToArray();
                query = query.Where(x =>
                    (isApplicationId && x.a.Id == applicationId) ||
                    statuses.Contains(x.a.Status) ||
                    x.a.ApplicationNumber.Contains(term) ||
                    x.a.ApplicationNumber.Replace("-", "").Contains(compact) ||
                    (x.a.ApprovalReference != null && x.a.ApprovalReference.Contains(term)) ||
                    x.a.CertificationName.Contains(term) || x.a.EmployeeId.Contains(term) ||
                    (x.a.ExamCode ?? "").Contains(term) ||
                    (x.a.ExamCode ?? "").Replace("-", "").Contains(compact) ||
                    x.a.Provider.Contains(term) ||
                    x.a.Category.Contains(term) ||
                    x.u.FullName.Contains(term) || (x.u.Email ?? "").Contains(term));
            }
        }
        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<TniApplicationStatus>(status, true, out var parsed))
            query = query.Where(x => x.a.Status == parsed);
        else if (string.IsNullOrWhiteSpace(search))
            // Default queue is open work only. An explicit search
            // (DEMO3, full Application ID, "Closed") must cover
            // every status, otherwise Approved/Rejected — Closed
            // claims can never be found by searching.
            query = query.Where(x => x.a.Status == TniApplicationStatus.Submitted
                || x.a.Status == TniApplicationStatus.UnderReview
                || x.a.Status == TniApplicationStatus.DocumentReviewRequired
                || x.a.Status == TniApplicationStatus.InformationRequested);
        query = sort?.ToLowerInvariant() switch
        {
            "employee" => direction == "asc" ? query.OrderBy(x => x.u.FullName) : query.OrderByDescending(x => x.u.FullName),
            "certification" => direction == "asc" ? query.OrderBy(x => x.a.CertificationName) : query.OrderByDescending(x => x.a.CertificationName),
            "amount" => direction == "asc" ? query.OrderBy(x => x.a.ActualAmountPaid) : query.OrderByDescending(x => x.a.ActualAmountPaid),
            "applicationid-asc" => query.OrderBy(x => x.a.ApplicationNumber).ThenBy(x => x.a.Id),
            "applicationid-desc" => query.OrderByDescending(x => x.a.ApplicationNumber).ThenBy(x => x.a.Id),
            _ => direction == "asc" ? query.OrderBy(x => x.a.CreatedAt) : query.OrderByDescending(x => x.a.CreatedAt)
        };
        var total = await query.CountAsync(ct);
        var rows = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var ids = rows.Select(x => x.a.Id).ToArray();
        var docs = await _db.TniApplicationDocuments.AsNoTracking().Where(x => ids.Contains(x.ApplicationId) && x.IsCurrent)
            .GroupBy(x => x.ApplicationId).Select(g => new { Id = g.Key, Count = g.Select(x => x.DocumentType).Distinct().Count() }).ToDictionaryAsync(x => x.Id, x => x.Count, ct);
        var assessmentRows = await _db.TniApplicationAssessments.AsNoTracking().Where(x => ids.Contains(x.ApplicationId))
            .OrderByDescending(x => x.AssessedAt).ThenByDescending(x => x.Id)
            .Select(x => new { x.Id, x.ApplicationId, x.AssessedAt, x.AssessmentJson }).ToListAsync(ct);
        var latestAssessments = assessmentRows.GroupBy(x => x.ApplicationId).ToDictionary(g => g.Key, g => g.First());
        var assessmentDates = latestAssessments.ToDictionary(x => x.Key, x => x.Value.AssessedAt);
        var latestAssessmentIds = latestAssessments.Values.Select(x => x.Id).ToArray();
        var reportIds = await _db.TniApplicationReports.AsNoTracking()
            .Where(report => ids.Contains(report.ApplicationId) && latestAssessmentIds.Contains(report.AssessmentId))
            .Select(report => new { report.ApplicationId, report.Id })
            .ToListAsync(ct);
        var finalJobRows = await _db.TniFinalDecisionJobs.AsNoTracking()
            .Where(job => ids.Contains(job.ApplicationId))
            .OrderByDescending(job => job.CreatedAtUtc)
            .Select(job => new { job.ApplicationId, job.Status })
            .ToListAsync(ct);
        var latestFinalJobs = finalJobRows.GroupBy(job => job.ApplicationId)
            .ToDictionary(group => group.Key, group => group.First().Status);
        var reportIdSet = reportIds.Select(report => report.Id).ToArray();
        var deliveryRows = await _db.TniReportEmailDeliveries.AsNoTracking()
            .Where(delivery => reportIdSet.Contains(delivery.ReportId))
            .Select(delivery => new { delivery.ReportId, delivery.ReportType, delivery.Status })
            .ToListAsync(ct);
        var deliveryByApplication = reportIds
            .GroupJoin(deliveryRows, report => report.Id, delivery => delivery.ReportId,
                (report, deliveries) => new { report.ApplicationId, Deliveries = deliveries.Select(x => (x.ReportType, x.Status)).ToArray() })
            .GroupBy(x => x.ApplicationId)
            .ToDictionary(group => group.Key, group => group.SelectMany(x => x.Deliveries).ToArray());
        var dispatchByApplication = await _db.TniReportDispatchJobs.AsNoTracking()
            .Where(job => ids.Contains(job.ApplicationId) && latestAssessmentIds.Contains(job.AssessmentId))
            .Select(job => new { job.ApplicationId, job.Status })
            .ToDictionaryAsync(job => job.ApplicationId, job => job.Status, ct);

        var items = rows.Select(x => new QueueItem(x.a.Id, x.a.ApplicationNumber, x.u.FullName, x.a.EmployeeId,
            x.a.CertificationName, x.a.Provider, x.a.ExamCode, x.a.ApprovalReference, x.a.ActualAmountPaid,
            latestAssessments.TryGetValue(x.a.Id, out var latest) ? RecommendedPayable(latest.AssessmentJson, x.a.ApprovedAmount, x.a.ActualAmountPaid) : null,
            x.a.Status.ToString(), HrStatusLabel(x.a.Status), x.a.CreatedAt,
            docs.GetValueOrDefault(x.a.Id), 4,
            latestAssessments.TryGetValue(x.a.Id, out var assessed) ? AssessmentSummary(assessed.AssessmentJson, assessed.AssessedAt) : "Assessment pending",
            EmailDeliverySummary(deliveryByApplication.GetValueOrDefault(x.a.Id), x.a.Status, latestFinalJobs.GetValueOrDefault(x.a.Id), dispatchByApplication.TryGetValue(x.a.Id, out var dispatchStatus) ? dispatchStatus : null), Convert.ToBase64String(x.a.RowVersion))).ToArray();
        return Ok(new PageResult<QueueItem>(items, page, pageSize, total));
    }

    [HttpGet("{applicationId:guid}")]
    public async Task<IActionResult> Details(Guid applicationId, CancellationToken ct)
    {
        var app = await _db.TniApplications.AsNoTracking().SingleOrDefaultAsync(x => x.Id == applicationId, ct);
        if (app is null) return NotFound();
        var employee = await _db.Users.AsNoTracking().Where(x => x.Id == app.EmployeeUserId)
            .Select(x => new { x.FullName, x.EmployeeId, x.Email }).SingleAsync(ct);
        var documentRows = await _db.TniApplicationDocuments.AsNoTracking().Where(x => x.ApplicationId == applicationId && (x.IsCurrent || x.IsPendingReplacement))
            .OrderBy(x => x.DocumentType).ThenByDescending(x => x.VersionNumber)
            .Select(x => new { x.Id, x.DocumentType, x.OriginalFileName, x.ContentType, x.FileSizeBytes, x.VerificationStatus, x.VerificationNotes, x.IsCurrent, x.IsPendingReplacement, x.VersionNumber, x.ReplacementUnlockedAtUtc, x.ReplacementUnlockReason, x.AnalysisLeaseExpiresAtUtc, IsAnalyzed = _db.TniDocumentExtractions.Any(e => e.DocumentId == x.Id) })
            .ToListAsync(ct);
        var docs = documentRows.Select(document =>
        {
            var verificationPercent = document.VerificationStatus switch
            {
                DocumentVerificationStatus.Verified => 100,
                DocumentVerificationStatus.RequiresReview => 50,
                DocumentVerificationStatus.Processing => 50,
                DocumentVerificationStatus.Rejected => 100,
                DocumentVerificationStatus.Failed => 25,
                _ => 10
            };
            var analysisPercent = document.IsAnalyzed ? 100 :
                document.AnalysisLeaseExpiresAtUtc is { } lease && lease > DateTime.UtcNow ? 50 :
                document.VerificationStatus == DocumentVerificationStatus.Failed ? 25 : 0;
            var overallPercent = (verificationPercent + analysisPercent) / 2;
            var progressStage = document.IsAnalyzed && document.VerificationStatus == DocumentVerificationStatus.Verified ? "Complete" :
                analysisPercent == 50 ? "Analysis running" :
                document.VerificationStatus == DocumentVerificationStatus.Processing ? "Verification running" :
                document.VerificationStatus == DocumentVerificationStatus.RequiresReview ? "Waiting for HR verification" :
                document.VerificationStatus == DocumentVerificationStatus.Rejected ? "Invalid — replacement unlocked" :
                document.VerificationStatus == DocumentVerificationStatus.Failed ? "Retrying automatically" : "Uploaded — queued";
            return new
            {
                document.Id, document.DocumentType, document.OriginalFileName, document.ContentType,
                document.FileSizeBytes, document.VerificationStatus, document.VerificationNotes,
                document.IsCurrent, document.IsPendingReplacement, document.VersionNumber,
                document.ReplacementUnlockedAtUtc, document.ReplacementUnlockReason, document.IsAnalyzed,
                verificationPercent, analysisPercent, overallPercent,
                remainingPercent = 100 - overallPercent, progressStage
            };
        }).ToArray();
        var assessment = await _db.TniApplicationAssessments.AsNoTracking().Where(x => x.ApplicationId == applicationId)
            .OrderByDescending(x => x.AssessedAt).ThenByDescending(x => x.Id).Select(x => new { x.Id, x.AssessmentJson, x.PolicyVersion, x.AssessedAt }).FirstOrDefaultAsync(ct);
        var timelineRows = await _db.TniApplicationWorkflowEvents.AsNoTracking().Where(x => x.ApplicationId == applicationId)
            .OrderBy(x => x.OccurredAtUtc).Select(x => new { x.EventType, x.FromStatus, x.ToStatus, x.ActorRole, x.Remarks, x.OccurredAtUtc }).ToListAsync(ct);
        var timeline = timelineRows.Select(x => new { x.EventType, x.FromStatus, x.ToStatus, ActorUserId = (Guid?)null, x.ActorRole, Remarks = SanitizeTimelineRemarks(x.Remarks), x.OccurredAtUtc }).ToList();
        var reportRows = assessment is null ? [] : await _db.TniApplicationReports.AsNoTracking()
            .Where(report => report.ApplicationId == applicationId && report.AssessmentId == assessment.Id)
            .Select(report => new { report.Id, report.ReportType, report.FileSizeBytes, report.GeneratedAt })
            .ToListAsync(ct);
        var reportIdsForDetails = reportRows.Select(report => report.Id).ToArray();
        var reportDeliveries = await _db.TniReportEmailDeliveries.AsNoTracking()
            .Where(delivery => reportIdsForDetails.Contains(delivery.ReportId))
            .Select(delivery => new { delivery.ReportId, delivery.ReportType, delivery.Status })
            .ToListAsync(ct);
        var reports = reportRows.Select(report => new
        {
            report.Id,
            report.ReportType,
            report.FileSizeBytes,
            report.GeneratedAt,
            EmailStatuses = reportDeliveries.Where(delivery => delivery.ReportId == report.Id)
                .Select(delivery => delivery.Status).ToArray()
        }).ToArray();
        var mailJob = assessment is null ? null : await _dispatchJobs.GetByAssessmentIdAsync(assessment.Id, ct);
        var mailComplete = mailJob?.Status == TniReportDispatchStatus.Completed ||
            (reportDeliveries.Any(x => x.ReportType == TniReportType.Employee && x.Status == TniReportEmailDeliveryStatus.Sent) &&
             reportDeliveries.Any(x => x.ReportType == TniReportType.HR && x.Status == TniReportEmailDeliveryStatus.Sent) &&
             reportDeliveries.All(x => x.Status == TniReportEmailDeliveryStatus.Sent));
        var workerEnabled = _configuration.GetValue<bool?>("ReportDispatch:Enabled") ?? true;
        var mailDispatch = new
        {
            status = assessment is null ? "AssessmentPending" : mailJob?.Status.ToString() ?? "NotQueued",
            attemptCount = mailJob?.AttemptCount ?? 0,
            nextAttemptAtUtc = mailComplete || mailJob is null || mailJob.Status == TniReportDispatchStatus.Processing || mailJob.NextAttemptAtUtc == DateTime.MaxValue ? (DateTime?)null : mailJob.NextAttemptAtUtc,
            lastErrorCode = mailJob?.LastErrorCode,
            updatedAtUtc = mailJob?.UpdatedAtUtc,
            workerEnabled,
            diagnostic = mailComplete ? null : assessment is null
                ? "Assessment pending; report mail is not queued yet."
                : !workerEnabled
                    ? "Mail delivery is temporarily unavailable and will retry when the service is restored."
                    : mailJob is null
                        ? "Assessment complete but mail dispatch is not queued. Use Resend email."
                        : mailJob.Status == TniReportDispatchStatus.Failed
                            ? $"Mail delivery needs another attempt (attempt {mailJob.AttemptCount}). It retries automatically; HR can also resend."
                            : mailJob.Status == TniReportDispatchStatus.Processing
                                ? $"Mail is being sent in the background (attempt {mailJob.AttemptCount})."
                                : mailJob.Status == TniReportDispatchStatus.Pending
                                    ? $"Mail is queued for delivery (attempt {mailJob.AttemptCount})."
                                    : $"Mail delivery is in progress (attempt {mailJob.AttemptCount})."
        };
        var finalJob = await _db.TniFinalDecisionJobs.AsNoTracking().Where(x => x.ApplicationId == applicationId)
            .OrderByDescending(x => x.CreatedAtUtc).Select(x => new { x.DecisionType, x.Status, x.AttemptCount, x.CompletedAtUtc, x.LastErrorCode, x.NextAttemptAtUtc }).FirstOrDefaultAsync(ct);
        var financeMail = new
        {
            status = finalJob is null ? "Not started yet" : finalJob.Status == "Sent" ? "Mail Sent" :
                finalJob.Status == "Pending" ? "Queued" :
                finalJob.Status == "Processing" ? "Sending" :
                finalJob.Status == "Failed" ? "Retrying automatically" : "In progress",
            finalJob?.DecisionType, attemptCount = finalJob?.AttemptCount ?? 0,
            sentAtUtc = finalJob?.CompletedAtUtc, finalJob?.LastErrorCode, nextAttemptAtUtc = finalJob is null || finalJob.Status == "Sent" ? (DateTime?)null : finalJob.NextAttemptAtUtc,
            diagnostic = finalJob is null ? "Finance-forwardable HR mail starts after final HR decision." :
                finalJob.Status == "Sent" ? "Employee final mail and HR Finance-forwardable mail: Mail Sent." :
                $"Final/Finance mail is being sent (attempt {finalJob.AttemptCount}). It retries automatically in the background."
        };
        var findingOverridePrefix = assessment is null ? null : $"AssessmentKey={assessment.Id};";
        var findingOverrides = timeline.Where(x => x.EventType == "AssessmentFindingOverridden" &&
                findingOverridePrefix != null && x.Remarks != null && x.Remarks.StartsWith(findingOverridePrefix))
            .Select(x => x.Remarks).Where(x => !string.IsNullOrWhiteSpace(x)).ToArray();
        return Ok(new { application = new { app.Id, app.ApplicationNumber, app.Status, statusLabel = HrStatusLabel(app.Status), app.EmployeeId, employee.FullName,
            employee.Email, app.CertificationName, app.Provider, app.ExamCode, app.ExamDate, app.Result,
            app.ApprovedAmount, app.ApprovalReference, app.ApprovalDate, app.OriginalExamFee, app.DiscountAmount,
            app.TaxAmount, app.ActualAmountPaid, app.HrApprovedAmount, app.ReviewerComments, app.CreatedAt, app.ReviewedAt,
            rowVersion = Convert.ToBase64String(app.RowVersion), canCurrentUserDecide =
                Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var reviewerId) && reviewerId != app.EmployeeUserId && app.Status is not (TniApplicationStatus.Approved or TniApplicationStatus.Rejected or TniApplicationStatus.Draft) }, documents = docs, assessment, timeline, reports, mailDispatch, financeMail, findingOverrides });
    }


    [HttpGet("{applicationId:guid}/reports/{reportId:guid}/download")]
    public async Task<IActionResult> DownloadReport(Guid applicationId, Guid reportId, CancellationToken ct)
    {
        var report = await _db.TniApplicationReports.AsNoTracking()
            .SingleOrDefaultAsync(x => x.ApplicationId == applicationId && x.Id == reportId, ct);
        if (report is null) return NotFound();
        try
        {
            var stream = await _storage.OpenReadAsync(report.StorageKey, ct);
            var fileName = report.ReportType == TniReportType.HR ? "hr-claim-report.pdf" : "employee-claim-report.pdf";
            return File(stream, "application/pdf", fileName);
        }
        catch (TNI.Application.Abstractions.Storage.DocumentStorageNotFoundException)
        {
            return StatusCode(410, new ProblemDetails { Title = "Generated report unavailable", Status = 410 });
        }
    }

    [HttpGet("{applicationId:guid}/documents/{documentId:guid}/download")]
    public async Task<IActionResult> Download(Guid applicationId, Guid documentId, CancellationToken ct)
    {
        var document = await _db.TniApplicationDocuments.AsNoTracking()
            .SingleOrDefaultAsync(x => x.ApplicationId == applicationId && x.Id == documentId, ct);
        if (document is null) return NotFound();
        try
        {
            var stream = await _storage.OpenReadAsync(document.StorageKey, ct);
            return File(stream, document.ContentType, document.OriginalFileName);
        }
        catch (TNI.Application.Abstractions.Storage.DocumentStorageNotFoundException)
        {
            return StatusCode(410, new ProblemDetails { Title = "Stored document unavailable", Status = 410 });
        }
    }

    /// <summary>Requeues assessment processing for an existing claim after HR has resolved document verification.</summary>
    [HttpPost("{applicationId:guid}/reprocess-assessment")]
    public async Task<IActionResult> ReprocessAssessment(Guid applicationId, CancellationToken ct)
    {
        var actorId = GetReviewerId();
        if (actorId is null) return Unauthorized();

        var application = await _db.TniApplications.SingleOrDefaultAsync(x => x.Id == applicationId, ct);
        if (application is null) return NotFound();
        if (application.EmployeeUserId == actorId) return Forbid();
        if (application.Status is not (TniApplicationStatus.Submitted or TniApplicationStatus.DocumentReviewRequired or TniApplicationStatus.UnderReview or TniApplicationStatus.InformationRequested))
            return Conflict(new ProblemDetails { Title = "Assessment recovery is only available for active claims.", Status = 409 });

        var allEffectiveDocuments = await _db.TniApplicationDocuments.AsNoTracking()
            .Where(x => x.ApplicationId == applicationId && (x.IsCurrent || x.IsPendingReplacement))
            .ToListAsync(ct);
        var currentDocuments = allEffectiveDocuments.GroupBy(x => x.DocumentType)
            .Select(g => g.OrderByDescending(x => x.IsPendingReplacement)
                .ThenByDescending(x => x.VerificationStatus == DocumentVerificationStatus.Verified)
                .ThenByDescending(x => x.VersionNumber).First()).ToList();
        var requiredTypes = new[] { TniDocumentType.SponsorshipApprovalLetter, TniDocumentType.BankStatement,
            TniDocumentType.ExamPaymentReceipt, TniDocumentType.ExamCertificate };
        var missingTypes = requiredTypes.Where(type => !currentDocuments.Any(x => x.DocumentType == type)).ToArray();
        if (missingTypes.Length > 0)
            return Conflict(new ProblemDetails { Title = "Required current documents are missing.", Detail = string.Join(", ", missingTypes), Status = 409 });

        var analyzedDocumentIds = await _db.TniDocumentExtractions.AsNoTracking().Where(x => currentDocuments.Select(d => d.Id).Contains(x.DocumentId)).Select(x => x.DocumentId).Distinct().ToListAsync(ct);
        var notAnalyzed = currentDocuments.Where(x => !analyzedDocumentIds.Contains(x.Id)).ToArray();
        if (notAnalyzed.Length > 0)
            return Conflict(new ProblemDetails { Title = "All current documents must be analysed successfully before assessment.", Detail = $"{notAnalyzed.Length} document(s) are not analysed.", Status = 409 });
        var unverified = currentDocuments.Where(x => x.VerificationStatus != DocumentVerificationStatus.Verified).ToArray();
        if (unverified.Length > 0)
            return Conflict(new ProblemDetails { Title = "All current documents must be verified before assessment recovery.", Detail = $"{unverified.Length} document(s) are not verified.", Status = 409 });

        if (application.Status is TniApplicationStatus.UnderReview or TniApplicationStatus.InformationRequested)
        {
            application.ReopenForDocumentProcessing();
            await _db.SaveChangesAsync(ct);
        }
        var correlationId = $"hr-reprocess:{actorId.Value:N}:{HttpContext.TraceIdentifier}";
        _logger.LogInformation("HR requested assessment recovery. ApplicationId={ApplicationId} CurrentDocumentCount={DocumentCount} CorrelationId={CorrelationId}",
            applicationId, currentDocuments.Count, correlationId);
        try
        {
            var queued = await _processingEnqueuer.EnqueueWhenReadyAsync(application, ct);
            if (!queued)
                return Conflict(new ProblemDetails { Title = "Claim is not ready for mail processing yet. Complete all required documents first.", Status = 409 });
            if (!queued)
                return Conflict(new ProblemDetails { Title = "Assessment recovery could not be queued for the current claim state.", Status = 409 });
            _logger.LogInformation("Assessment recovery queued. ApplicationId={ApplicationId} CorrelationId={CorrelationId}", applicationId, correlationId);
            return Accepted(new { applicationId, status = "ProcessingQueued", correlationId });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Assessment recovery enqueue failed. ApplicationId={ApplicationId} CorrelationId={CorrelationId}",
                applicationId, correlationId);
            return Problem(title: "Assessment recovery could not be queued.", statusCode: 500);
        }
    }

    [HttpPost("{applicationId:guid}/documents/{documentId:guid}/verify")]
    public async Task<IActionResult> VerifyDocument(Guid applicationId, Guid documentId, CancellationToken ct)
    {
        if (!await IsReviewableDocumentAsync(applicationId, documentId, ct)) return NotFound();
        var actorId = GetReviewerId();
        if (actorId is null) return Unauthorized();
        var application = await _db.TniApplications.SingleOrDefaultAsync(x => x.Id == applicationId, ct);
        if (application is null) return NotFound();
        if (application.EmployeeUserId == actorId.Value) return Forbid();
        if (application.Status is TniApplicationStatus.Approved or TniApplicationStatus.Rejected or TniApplicationStatus.Draft)
            return Conflict(new ProblemDetails { Title = "Closed claims cannot change document verification.", Status = 409 });
        try
        {
            var result = await _verification.VerifyAsSystemAsync(applicationId, documentId,
                $"hr:{actorId.Value:N}:{HttpContext.TraceIdentifier}", ct);
            if (result is null) return NotFound();
            var processingQueued = await QueueProcessingAfterDocumentChangeAsync(application, ct);
            return Ok(new { documentId, status = result.Status.ToString(), result.Notes, processingQueued });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new ProblemDetails { Title = "Document cannot be verified in its current state", Detail = ex.Message, Status = 409 });
        }
    }

    [HttpPost("{applicationId:guid}/documents/{documentId:guid}/analyze")]
    public async Task<IActionResult> AnalyzeDocument(Guid applicationId, Guid documentId, CancellationToken ct)
    {
        if (!await IsReviewableDocumentAsync(applicationId, documentId, ct)) return NotFound();
        var actorId = GetReviewerId();
        if (actorId is null) return Unauthorized();
        var application = await _db.TniApplications.SingleOrDefaultAsync(x => x.Id == applicationId, ct);
        if (application is null) return NotFound();
        if (application.EmployeeUserId == actorId.Value) return Forbid();
        if (application.Status is TniApplicationStatus.Approved or TniApplicationStatus.Rejected or TniApplicationStatus.Draft)
            return Conflict(new ProblemDetails { Title = "Closed claims cannot re-run document analysis.", Status = 409 });
        try
        {
            var result = await _analysis.AnalyzeAsSystemAsync(applicationId, documentId,
                $"hr:{actorId.Value:N}:{HttpContext.TraceIdentifier}", ct, forceRefresh: true);
            if (result is null) return NotFound();
            var processingQueued = await QueueProcessingAfterDocumentChangeAsync(application, ct);
            return Ok(new { documentId, status = "Analyzed", result, processingQueued });
        }
        catch (DocumentAnalysisInProgressException ex)
        {
            return Conflict(new ProblemDetails { Title = "Document analysis is already in progress", Detail = ex.Message, Status = 409 });
        }
    }

    [HttpPost("{applicationId:guid}/documents/{documentId:guid}/manual-review")]
    public async Task<IActionResult> ResolveManualDocumentReview(Guid applicationId, Guid documentId,
        [FromBody] ManualDocumentReviewRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Notes) || request.Notes.Trim().Length > 2000)
            return BadRequest(new ProblemDetails { Title = "Manual review notes are required and must not exceed 2000 characters", Status = 400 });
        var actorId = GetReviewerId();
        if (actorId is null) return Unauthorized();
        var existingApplication = await _db.TniApplications.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == applicationId, ct);
        if (existingApplication is null) return NotFound();
        if (existingApplication.EmployeeUserId == actorId.Value) return Forbid();
        if (existingApplication.Status is TniApplicationStatus.Approved or TniApplicationStatus.Rejected or TniApplicationStatus.Draft)
            return Conflict(new ProblemDetails { Title = "Closed claims cannot change document verification.", Status = 409 });
        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var document = await _db.TniApplicationDocuments.SingleOrDefaultAsync(x =>
            x.ApplicationId == applicationId && x.Id == documentId && (x.IsCurrent || x.IsPendingReplacement), ct);
        if (document is null) return NotFound();
        var fromStatus = document.VerificationStatus.ToString();
        try
        {
            document.ResolveManualReview(request.Verified, request.Notes);
            _db.TniApplicationWorkflowEvents.Add(TniApplicationWorkflowEvent.Create(applicationId,
                "HrDocumentManualReview", fromStatus, document.VerificationStatus.ToString(), actorId,
                ActorRole, $"Document {documentId:D} manually reviewed.", HttpContext.TraceIdentifier));
            await _db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            var application = await _db.TniApplications.SingleOrDefaultAsync(x => x.Id == applicationId, ct);
            // Any manual resolution (verified or rejected) refreshes the
            // workflow: a verified pending replacement is analysed,
            // auto-activated and assessed; a rejected one routes back to
            // replacement-required instead of leaving a stale assessment.
            var processingQueued = application is not null &&
                await QueueProcessingAfterDocumentChangeAsync(application, ct);
            return Ok(new { documentId, status = document.VerificationStatus.ToString(), processingQueued });
        }
        catch (InvalidOperationException ex)
        {
            await transaction.RollbackAsync(ct);
            return Conflict(new ProblemDetails { Title = "Document is not awaiting manual review", Detail = ex.Message, Status = 409 });
        }
    }


    [HttpPost("{applicationId:guid}/documents/{documentId:guid}/unlock-replacement")]
    public async Task<IActionResult> UnlockReplacement(Guid applicationId, Guid documentId,
        [FromBody] UnlockDocumentRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 1000)
            return BadRequest(new ProblemDetails { Title = "Unlock reason is required (max 1000 characters).", Status = 400 });
        var actorId = GetReviewerId(); if (actorId is null) return Unauthorized();
        var app = await _db.TniApplications.SingleOrDefaultAsync(x => x.Id == applicationId, ct);
        if (app is null) return NotFound(); if (app.EmployeeUserId == actorId) return Forbid();
        if (app.Status is TniApplicationStatus.Approved or TniApplicationStatus.Rejected or TniApplicationStatus.Draft)
            return Conflict(new ProblemDetails { Title = "Closed claims cannot unlock documents.", Status = 409 });
        var document = await _db.TniApplicationDocuments.SingleOrDefaultAsync(x =>
            x.ApplicationId == applicationId && x.Id == documentId && x.IsCurrent, ct);
        if (document is null) return NotFound();
        if (await _db.TniApplicationDocuments.AnyAsync(x => x.ApplicationId == applicationId &&
            x.DocumentType == document.DocumentType && x.IsPendingReplacement, ct))
            return Conflict(new ProblemDetails { Title = "A replacement is already pending for this document.", Status = 409 });
        try
        {
            document.UnlockReplacement(actorId.Value, request.Reason);
            _db.TniApplicationWorkflowEvents.Add(TniApplicationWorkflowEvent.Create(applicationId,
                "HrDocumentReplacementUnlocked", app.Status.ToString(), app.Status.ToString(), actorId,
                ActorRole, $"Only {document.DocumentType} unlocked for replacement. Reason: {request.Reason.Trim()}", HttpContext.TraceIdentifier));
            await _db.SaveChangesAsync(ct);
            _logger.LogInformation("HR unlocked one claim document for replacement. ApplicationId={ApplicationId} DocumentId={DocumentId} DocumentType={DocumentType} ActorUserId={ActorUserId}",
                applicationId, documentId, document.DocumentType, actorId);
            return Ok(new { documentId, status = "ReplacementUnlocked", documentType = document.DocumentType.ToString() });
        }
        catch (InvalidOperationException ex) { return Conflict(new ProblemDetails { Title = "Document cannot be unlocked", Detail = ex.Message, Status = 409 }); }
    }

    [HttpPost("{applicationId:guid}/assessment/findings/override")]
    public async Task<IActionResult> OverrideFinding(Guid applicationId,
        [FromBody] OverrideFindingRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.FindingKey) || string.IsNullOrWhiteSpace(request.Label) ||
            string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 1000)
            return BadRequest(new ProblemDetails { Title = "Finding and override reason are required (reason max 1000 characters).", Status = 400 });
        var actorId = GetReviewerId(); if (actorId is null) return Unauthorized();
        var app = await _db.TniApplications.SingleOrDefaultAsync(x => x.Id == applicationId, ct);
        if (app is null) return NotFound(); if (app.EmployeeUserId == actorId) return Forbid();
        if (app.Status is TniApplicationStatus.Approved or TniApplicationStatus.Rejected or TniApplicationStatus.Draft)
            return Conflict(new ProblemDetails { Title = "Closed claims cannot override assessment findings.", Status = 409 });
        var latestAssessment = await _db.TniApplicationAssessments.AsNoTracking()
            .Where(x => x.ApplicationId == applicationId).OrderByDescending(x => x.AssessedAt).ThenByDescending(x => x.Id)
            .Select(x => new { x.Id, x.AssessmentJson }).FirstOrDefaultAsync(ct);
        if (latestAssessment is null)
            return Conflict(new ProblemDetails { Title = "Assessment must exist before overriding a finding.", Status = 409 });
        var latestAssessmentJson = latestAssessment.AssessmentJson;
        var findingSeverity = FindFindingSeverity(latestAssessmentJson, request.FindingKey, request.Label);
        if (findingSeverity is null)
            return Conflict(new ProblemDetails { Title = "Assessment finding was not found in the latest assessment.", Status = 409 });
        if (findingSeverity == "Information")
            return Conflict(new ProblemDetails { Title = "Information findings do not require an HR override.", Status = 409 });
        var key = $"AssessmentKey={latestAssessment.Id};{request.FindingKey.Trim()}";
        var already = await _db.TniApplicationWorkflowEvents.AnyAsync(x => x.ApplicationId == applicationId &&
            x.EventType == "AssessmentFindingOverridden" && x.Remarks != null && x.Remarks.StartsWith(key + " |"), ct);
        if (already) return Conflict(new ProblemDetails { Title = "Finding already overridden.", Status = 409 });
        _db.TniApplicationWorkflowEvents.Add(TniApplicationWorkflowEvent.Create(applicationId,
            "AssessmentFindingOverridden", app.Status.ToString(), app.Status.ToString(), actorId,
            ActorRole, $"{key} | {request.Label.Trim()} | Reason: {request.Reason.Trim()}", HttpContext.TraceIdentifier));
        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("HR overrode assessment finding. ApplicationId={ApplicationId} FindingLabel={FindingLabel} ActorUserId={ActorUserId}",
            applicationId, request.Label.Trim(), actorId);
        return Ok(new { applicationId, status = "FindingOverridden", findingKey = key });
    }

    /// <summary>HR resend: requeues report/mail dispatch only when mail is not sent or failed. Sent mail is never resent.</summary>
    [HttpPost("{applicationId:guid}/resend-email")]
    public async Task<IActionResult> ResendEmail(Guid applicationId, CancellationToken ct)
    {
        var actorId = GetReviewerId();
        if (actorId is null) return Unauthorized();
        var application = await _db.TniApplications.AsNoTracking().SingleOrDefaultAsync(x => x.Id == applicationId, ct);
        if (application is null) return NotFound();
        if (application.EmployeeUserId == actorId) return Forbid();
        if (application.Status is TniApplicationStatus.Approved or TniApplicationStatus.Rejected or TniApplicationStatus.Draft)
            return Conflict(new ProblemDetails { Title = "Closed or draft claims cannot resend report mail.", Status = 409 });
        var assessment = await _db.TniApplicationAssessments.AsNoTracking()
            .Where(x => x.ApplicationId == applicationId).OrderByDescending(x => x.AssessedAt).ThenByDescending(x => x.Id)
            .Select(x => new { x.Id }).FirstOrDefaultAsync(ct);
        if (assessment is null)
        {
            // Before assessment, HR Resend retries the HR-verification-required
            // employee email via durable processing (deduplicated once sent).
            var queued = await _processingEnqueuer.EnqueueWhenReadyAsync(application, ct);
            _logger.LogInformation(
                "HR resend before assessment queued processing/HR-verification email. ApplicationId={ApplicationId} ApplicationStatus={ApplicationStatus} ProcessingQueued={ProcessingQueued} ActorUserId={ActorUserId}",
                applicationId, application.Status, queued, actorId);
            return Accepted(new
            {
                applicationId,
                status = application.Status == TniApplicationStatus.DocumentReviewRequired
                    ? "HrVerificationEmailQueued" : "ProcessingQueued",
                message = application.Status == TniApplicationStatus.DocumentReviewRequired
                    ? "HR verification required email queued/retrying. It is sent once per document set; already-sent mail is not resent."
                    : "Claim processing queued/retrying. Report mail starts after analysis and assessment."
            });
        }
        var reportIds = await _db.TniApplicationReports.AsNoTracking()
            .Where(x => x.AssessmentId == assessment.Id).Select(x => x.Id).ToArrayAsync(ct);
        var deliveries = await _db.TniReportEmailDeliveries.AsNoTracking()
            .Where(x => reportIds.Contains(x.ReportId)).Select(x => x.Status).ToArrayAsync(ct);
        if (deliveries.Length > 0 && deliveries.All(x => x == TniReportEmailDeliveryStatus.Sent))
            return Conflict(new ProblemDetails { Title = "Mail Sent", Detail = "Employee and HR mail are already sent, so resend is not needed.", Status = 409 });
        var before = await _dispatchJobs.GetByAssessmentIdAsync(assessment.Id, ct);
        var job = await _dispatchJobs.RequeueAsync(assessment.Id, applicationId, ct);
        var workerEnabled = _configuration.GetValue<bool?>("ReportDispatch:Enabled") ?? true;
        if (!workerEnabled)
            _logger.LogWarning(
                "HR resend requeued claim mail but dispatch worker is DISABLED, so it will stay queued. Set ReportDispatch:Enabled=true in Azure App Configuration and restart the API. ApplicationId={ApplicationId} AssessmentId={AssessmentId} DispatchJobId={DispatchJobId} PreviousStatus={PreviousStatus} DispatchStatus={DispatchStatus} ActorUserId={ActorUserId}",
                applicationId, assessment.Id, job.Id, before?.Status.ToString() ?? "NotQueued", job.Status, actorId);
        else
            _logger.LogInformation(
                "HR requested claim mail resend. ApplicationId={ApplicationId} AssessmentId={AssessmentId} DispatchJobId={DispatchJobId} PreviousStatus={PreviousStatus} DispatchStatus={DispatchStatus} Attempt={Attempt} NextAttemptAtUtc={NextAttemptAtUtc} ActorUserId={ActorUserId}",
                applicationId, assessment.Id, job.Id, before?.Status.ToString() ?? "NotQueued",
                job.Status, job.AttemptCount, job.NextAttemptAtUtc, actorId);
        return Accepted(new
        {
            applicationId,
            status = job.Status == TniReportDispatchStatus.Processing ? "MailProcessing" : "MailResendQueued",
            dispatchStatus = job.Status.ToString(),
            dispatchAttemptCount = job.AttemptCount,
            dispatchNextAttemptAtUtc = job.NextAttemptAtUtc,
            dispatchLastErrorCode = job.LastErrorCode,
            workerEnabled,
            message = !workerEnabled
                ? "Mail is queued and will retry automatically when mail delivery is restored."
                : job.Status == TniReportDispatchStatus.Processing
                    ? "Mail is already processing in the background."
                    : "Mail resend queued and will be sent in the background."
        });
    }

    private sealed record ParsedFinding(string Code, string Title, string Message, string Severity)
    {
        public string Key => $"{Code}|{Title}|{Message}";
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement element, string name, out JsonElement value)
    {
        foreach (var property in element.EnumerateObject())
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            { value = property.Value; return true; }
        value = default; return false;
    }

    private static string? JsonString(JsonElement element, params string[] names)
    {
        foreach (var name in names)
            if (TryGetPropertyIgnoreCase(element, name, out var value) && value.ValueKind == JsonValueKind.String)
                return value.GetString();
        return null;
    }

    private static string ParseSeverity(JsonElement finding)
    {
        if (!TryGetPropertyIgnoreCase(finding, "severity", out var severity)) return "RequiresReview";
        if (severity.ValueKind == JsonValueKind.Number && severity.TryGetInt32(out var numeric))
            return numeric switch { 1 => "Information", 2 => "Warning", 3 => "RequiresReview", 4 => "NonCompliance", _ => "RequiresReview" };
        var text = severity.GetString()?.Replace(" ", string.Empty).Replace("_", string.Empty);
        return text?.ToLowerInvariant() switch
        {
            "information" => "Information",
            "warning" => "Warning",
            "requiresreview" => "RequiresReview",
            "noncompliance" => "NonCompliance",
            _ => "RequiresReview"
        };
    }

    private static List<ParsedFinding> ParseFindings(string assessmentJson)
    {
        var findings = new List<ParsedFinding>();
        void Collect(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                if (TryGetPropertyIgnoreCase(element, "findings", out var array) && array.ValueKind == JsonValueKind.Array)
                    foreach (var finding in array.EnumerateArray())
                    {
                        if (finding.ValueKind != JsonValueKind.Object) continue;
                        var code = JsonString(finding, "code") ?? string.Empty;
                        var title = JsonString(finding, "category", "rule", "title") ?? code;
                        var message = JsonString(finding, "message", "description") ?? string.Empty;
                        findings.Add(new ParsedFinding(code, title, message, ParseSeverity(finding)));
                    }
                foreach (var property in element.EnumerateObject()) Collect(property.Value);
            }
            else if (element.ValueKind == JsonValueKind.Array)
                foreach (var item in element.EnumerateArray()) Collect(item);
        }
        using var document = JsonDocument.Parse(assessmentJson);
        Collect(document.RootElement);
        return findings.GroupBy(f => f.Key, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
    }

    private static string[] UnresolvedAdverseFindings(string assessmentJson, IEnumerable<string?> overrideRemarks)
    {
        var overrides = overrideRemarks.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!).ToArray();
        List<ParsedFinding> findings;
        try { findings = ParseFindings(assessmentJson); }
        catch (JsonException) { return ["Assessment findings could not be read."]; }
        return findings
            .Where(f => !f.Severity.Equals("Information", StringComparison.OrdinalIgnoreCase))
            .Where(f => !overrides.Any(o =>
            {
                var separator = o.IndexOf(';');
                var exact = separator >= 0 ? o[(separator + 1)..] : o;
                return exact.StartsWith(f.Key + " |", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(exact.Trim(), f.Key, StringComparison.OrdinalIgnoreCase);
            }))
            .Select(f => $"{f.Title}: {f.Message}")
            .ToArray();
    }

    private static decimal? RecommendedPayable(string assessmentJson, decimal? approvedAmount, decimal actualAmountPaid)
    {
        try
        {
            var findings = ParseFindings(assessmentJson);
            if (findings.Any(f => !f.Severity.Equals("Information", StringComparison.OrdinalIgnoreCase))) return null;
            using var document = JsonDocument.Parse(assessmentJson);
            decimal? amount = null;
            if (TryGetPropertyIgnoreCase(document.RootElement, "recommendedPayableAmount", out var recommended) &&
                recommended.ValueKind == JsonValueKind.Number && recommended.TryGetDecimal(out var value)) amount = value;
            else if (TryGetPropertyIgnoreCase(document.RootElement, "policyEvaluation", out var policy) &&
                     TryGetPropertyIgnoreCase(policy, "individualCost", out var individual) &&
                     individual.ValueKind == JsonValueKind.Number && individual.TryGetDecimal(out var cost)) amount = cost;
            if (amount is null or <= 0) return null;
            var capped = Math.Min(amount.Value, Math.Min(approvedAmount ?? actualAmountPaid, actualAmountPaid));
            return capped > 0 ? decimal.Round(capped, 2, MidpointRounding.AwayFromZero) : null;
        }
        catch (JsonException) { return null; }
    }

    private static string AssessmentSummary(string assessmentJson, DateTime assessedAt)
    {
        try
        {
            var findings = ParseFindings(assessmentJson);
            var adverse = findings.Count(f => !f.Severity.Equals("Information", StringComparison.OrdinalIgnoreCase));
            return adverse == 0
                ? $"Assessed {assessedAt:dd MMM yyyy} · No adverse findings"
                : $"Assessed {assessedAt:dd MMM yyyy} · {adverse} adverse finding{(adverse == 1 ? string.Empty : "s")} — HR review required";
        }
        catch (JsonException) { return $"Assessed {assessedAt:dd MMM yyyy} · Assessment needs refresh"; }
    }

    private async Task<bool> QueueProcessingAfterDocumentChangeAsync(TniApplication application, CancellationToken ct)
    {
        if (application.Status is TniApplicationStatus.Approved or TniApplicationStatus.Rejected or TniApplicationStatus.Draft)
            return false;
        var requiredTypes = new[] { TniDocumentType.SponsorshipApprovalLetter, TniDocumentType.BankStatement,
            TniDocumentType.ExamPaymentReceipt, TniDocumentType.ExamCertificate };
        var presentTypes = await _db.TniApplicationDocuments.AsNoTracking()
            .Where(x => x.ApplicationId == application.Id && (x.IsCurrent || x.IsPendingReplacement))
            .Select(x => x.DocumentType).Distinct().ToListAsync(ct);
        if (!requiredTypes.All(presentTypes.Contains)) return false;
        if (application.Status is TniApplicationStatus.UnderReview or TniApplicationStatus.InformationRequested)
        {
            var previousStatus = application.Status;
            var previousComments = application.ReviewerComments;
            application.ReopenForDocumentProcessing();
            _db.TniApplicationWorkflowEvents.Add(TniApplicationWorkflowEvent.Create(application.Id,
                "DocumentChangeReprocessing", previousStatus.ToString(), application.Status.ToString(), null,
                "System", previousStatus == TniApplicationStatus.InformationRequested &&
                    !string.IsNullOrWhiteSpace(previousComments)
                    ? $"Document changed after information was requested: {previousComments}"
                    : "Document changed; verification, analysis and assessment will refresh.",
                HttpContext.TraceIdentifier));
            await _db.SaveChangesAsync(ct);
        }
        var queued = await _processingEnqueuer.EnqueueWhenReadyAsync(application, ct);
        _logger.LogInformation(
            "Claim processing queued after HR document change. ApplicationId={ApplicationId} ApplicationStatus={ApplicationStatus} ProcessingQueued={ProcessingQueued}",
            application.Id, application.Status, queued);
        return queued;
    }

    private static string? FindFindingSeverity(string assessmentJson, string findingKey, string label)
    {
        try
        {
            var finding = ParseFindings(assessmentJson).FirstOrDefault(f =>
                string.Equals(f.Key, findingKey.Trim(), StringComparison.OrdinalIgnoreCase));
            return finding?.Severity;
        }
        catch (JsonException) { return null; }
    }

    private static string? SanitizeTimelineRemarks(string? remarks)
    {
        if (string.IsNullOrWhiteSpace(remarks)) return remarks;
        var safe = System.Text.RegularExpressions.Regex.Replace(remarks,
            @"(?i)^\s*(?:AssessmentKey|NotificationKey)\s*=\s*[^;]+;\s*", string.Empty);
        // Final/dispatch/processing job IDs in every written format:
        // JobId=, Job ID:, job_id, "jobId":"...", Final Job ID - {guid},
        // Job #123, JobId {guid}, dispatch-job-id / value, and similar.
        safe = System.Text.RegularExpressions.Regex.Replace(safe,
            @"(?i)(?<![A-Za-z0-9])[\x22']?(?:(?:final|dispatch|processing|report|mail|background)[\s_-]*)?job(?:[\s_-]*(?:id|identifier|key|reference|ref)[\x22']?\s*(?:[:=#|/\\>\-–—]+)?|[\s_-]*(?:[:=#|/\\>\-–—]+)|[\s_-]+(?=(?:[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}|[0-9a-f]{32})\b))\s*[\x22'\(\[\{]?\s*(?:[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}|[0-9a-f]{32}|[A-Za-z0-9][A-Za-z0-9_.-]{2,})[\x22'\)\]\}]?", string.Empty);
        safe = System.Text.RegularExpressions.Regex.Replace(safe,
            @"(?i)\b(?:Document[\s_-]*Id|Application[\s_-]*Id|Correlation[\s_-]*Id|Trace[\s_-]*Id|AssessmentKey|NotificationKey)\s*[:=#-]?\s*[A-Za-z0-9_-]+", string.Empty);
        safe = System.Text.RegularExpressions.Regex.Replace(safe,
            @"(?i)\b[0-9a-f]{32}\b", string.Empty);
        safe = System.Text.RegularExpressions.Regex.Replace(safe,
            @"(?i)\b[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\b", string.Empty);
        safe = System.Text.RegularExpressions.Regex.Replace(safe,
            @"(?i)\b[A-Za-z]+Exception\b", "processing issue");
        safe = System.Text.RegularExpressions.Regex.Replace(safe, @"\(\s*\)|\[\s*\]|\{\s*\}", string.Empty);
        safe = System.Text.RegularExpressions.Regex.Replace(safe, @"\s{2,}", " ").Trim(' ', ';', ',');
        return string.IsNullOrWhiteSpace(safe) ? "Claim updated." : safe;
    }

    private static string EmailDeliverySummary(
        (TNI.Domain.Enums.TniReportType ReportType, TNI.Domain.Enums.TniReportEmailDeliveryStatus Status)[]? deliveries,
        TniApplicationStatus claimStatus, string? finalMailStatus,
        TNI.Domain.Enums.TniReportDispatchStatus? dispatchStatus = null)
    {
        // Closed queue email reflects the final decision mail, not stale
        // deliveries from superseded assessments.
        if (claimStatus is TniApplicationStatus.Approved or TniApplicationStatus.Rejected)
        {
            if (string.Equals(finalMailStatus, "Sent", StringComparison.OrdinalIgnoreCase)) return "Mail Sent";
            if (string.Equals(finalMailStatus, "Failed", StringComparison.OrdinalIgnoreCase)) return "Delivery issue";
            if (finalMailStatus is not null) return "Queued";
        }
        // Open queue: employee + HR report mail both sent is Mail Sent,
        // even if a duplicate/superseded delivery row is still pending or
        // failed, and a completed dispatch for the latest assessment is
        // authoritative even when delivery rows are missing.
        if (dispatchStatus == TNI.Domain.Enums.TniReportDispatchStatus.Completed) return "Mail Sent";
        if (deliveries is null || deliveries.Length == 0)
            return dispatchStatus is null ? "Not available" : "Queued";
        var employeeSent = deliveries.Any(d => d.ReportType == TNI.Domain.Enums.TniReportType.Employee
            && d.Status == TNI.Domain.Enums.TniReportEmailDeliveryStatus.Sent);
        var hrSent = deliveries.Any(d => d.ReportType == TNI.Domain.Enums.TniReportType.HR
            && d.Status == TNI.Domain.Enums.TniReportEmailDeliveryStatus.Sent);
        if (employeeSent && hrSent) return "Mail Sent";
        if (deliveries.Any(d => d.Status == TNI.Domain.Enums.TniReportEmailDeliveryStatus.Failed
                && !deliveries.Any(sent => sent.ReportType == d.ReportType
                    && sent.Status == TNI.Domain.Enums.TniReportEmailDeliveryStatus.Sent)))
            return "Delivery issue";
        if (deliveries.Any(d => d.Status is TNI.Domain.Enums.TniReportEmailDeliveryStatus.Pending
                or TNI.Domain.Enums.TniReportEmailDeliveryStatus.Processing)) return "Queued";
        return employeeSent || hrSent ? "Queued" : "Pending";
    }

    private Guid? GetReviewerId() => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    private Task<bool> IsReviewableDocumentAsync(Guid applicationId, Guid documentId, CancellationToken ct) =>
        _db.TniApplicationDocuments.AnyAsync(x => x.ApplicationId == applicationId && x.Id == documentId &&
            (x.IsCurrent || x.IsPendingReplacement), ct);

    [HttpGet("{applicationId:guid}/timeline")]
    public async Task<IActionResult> Timeline(Guid applicationId, CancellationToken ct)
    {
        if (!await _db.TniApplications.AnyAsync(x => x.Id == applicationId, ct)) return NotFound();
        var rows = await _db.TniApplicationWorkflowEvents.AsNoTracking().Where(x => x.ApplicationId == applicationId)
            .OrderBy(x => x.OccurredAtUtc).Select(x => new { x.EventType, x.FromStatus, x.ToStatus, x.ActorRole, x.Remarks, x.OccurredAtUtc }).ToListAsync(ct);
        return Ok(rows.Select(x => new { x.EventType, x.FromStatus, x.ToStatus, x.ActorRole, Remarks = SanitizeTimelineRemarks(x.Remarks), x.OccurredAtUtc }));
    }

    [HttpPost("{applicationId:guid}/approve")]
    public Task<IActionResult> Approve(Guid applicationId, [FromBody] DecisionRequest request, CancellationToken ct) =>
        Decide(applicationId, request, "Approve", ct);
    [HttpPost("{applicationId:guid}/reject")]
    public Task<IActionResult> Reject(Guid applicationId, [FromBody] DecisionRequest request, CancellationToken ct) =>
        Decide(applicationId, request, "Reject", ct);
    [HttpPost("{applicationId:guid}/request-information")]
    public Task<IActionResult> RequestInformation(Guid applicationId, [FromBody] DecisionRequest request, CancellationToken ct) =>
        Decide(applicationId, request, "RequestInformation", ct);

    private static string HrStatusLabel(TniApplicationStatus status) => status.GetHrLabel();

    private async Task<IActionResult> Decide(Guid applicationId, DecisionRequest request, string action, CancellationToken ct)
    {
        if (request.Remarks is { Length: > 2000 } || request.Reason is { Length: > 2000 })
            return BadRequest(new ProblemDetails { Title = "Remarks/reason must be 2000 characters or fewer", Status = 400 });
        var actorText = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(actorText, out var actorId)) return Unauthorized();
        var keyText = Request.Headers["Idempotency-Key"].FirstOrDefault();
        if (!Guid.TryParse(keyText, out var key) || key == Guid.Empty)
            return BadRequest(new ProblemDetails { Title = "Idempotency-Key header required", Status = 400 });
        var hashSource = JsonSerializer.Serialize(new { action, request });
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(hashSource)));
        var app = await _db.TniApplications.SingleOrDefaultAsync(x => x.Id == applicationId, ct);
        if (app is null) return NotFound();
        if (app.EmployeeUserId == actorId) return Forbid();
        var existing = await _db.TniDecisionIdempotencies.AsNoTracking()
            .SingleOrDefaultAsync(x => x.ApplicationId == applicationId && x.IdempotencyKey == key, ct);
        if (existing is not null)
            return existing.RequestHash == hash ? StatusCode(existing.HttpStatusCode, JsonSerializer.Deserialize<JsonElement>(existing.ResponseJson))
                : Conflict(new ProblemDetails { Title = "Idempotency key reused with different request", Status = 409 });
        if (string.IsNullOrWhiteSpace(request.ExpectedRowVersion))
            return BadRequest(new ProblemDetails { Title = "ExpectedRowVersion is required", Status = 400 });
        byte[] expected;
        try { expected = Convert.FromBase64String(request.ExpectedRowVersion); }
        catch (FormatException) { return BadRequest(new ProblemDetails { Title = "Invalid row version", Status = 400 }); }
        if (!expected.SequenceEqual(app.RowVersion))
            return Conflict(new ProblemDetails { Title = "Application changed; refresh before deciding", Status = 409 });
        var from = app.Status.ToString();
        try
        {
            if (app.Status != TniApplicationStatus.UnderReview)
                return Conflict(new ProblemDetails { Title = "Claim is not ready for HR decision. Complete document verification and assessment first.", Status = 409 });
            if (await _db.TniApplicationDocuments.AnyAsync(x => x.ApplicationId == applicationId && x.IsPendingReplacement, ct))
                return Conflict(new ProblemDetails { Title = "A document replacement is still pending. Complete its verification, analysis and assessment before deciding.", Status = 409 });
            if (action == "Approve")
            {
                var currentDocuments = await _db.TniApplicationDocuments.AsNoTracking().Where(x => x.ApplicationId == applicationId && x.IsCurrent).ToListAsync(ct);
                var requiredTypes = new[] { TniDocumentType.SponsorshipApprovalLetter, TniDocumentType.BankStatement,
                    TniDocumentType.ExamPaymentReceipt, TniDocumentType.ExamCertificate };
                var effectiveDocuments = currentDocuments.GroupBy(x => x.DocumentType)
                    .Select(g => g.OrderByDescending(x => x.VerificationStatus == DocumentVerificationStatus.Verified)
                        .ThenByDescending(x => x.VersionNumber).First()).ToList();
                if (effectiveDocuments.Any(x => x.ReplacementUnlockedAtUtc != null))
                    return Conflict(new ProblemDetails { Title = "A document is unlocked for replacement. Complete replacement, verification, analysis and assessment before approval.", Status = 409 });
                if (!requiredTypes.All(type => effectiveDocuments.Any(x => x.DocumentType == type &&
                        x.VerificationStatus == DocumentVerificationStatus.Verified)))
                    return Conflict(new ProblemDetails { Title = "All required documents must be verified before approval.", Status = 409 });
                var analyzedIds = await _db.TniDocumentExtractions.AsNoTracking()
                    .Where(x => effectiveDocuments.Select(d => d.Id).Contains(x.DocumentId))
                    .Select(x => x.DocumentId).Distinct().ToListAsync(ct);
                if (!requiredTypes.All(type => effectiveDocuments.Any(x => x.DocumentType == type && analyzedIds.Contains(x.Id))))
                    return Conflict(new ProblemDetails { Title = "All required documents must be analysed before approval.", Status = 409 });
                var latestAssessment = await _db.TniApplicationAssessments.AsNoTracking()
                    .Where(x => x.ApplicationId == applicationId).OrderByDescending(x => x.AssessedAt).ThenByDescending(x => x.Id)
                    .Select(x => new { x.Id, x.AssessmentJson, x.PolicyVersion }).FirstOrDefaultAsync(ct);
                if (latestAssessment is null)
                    return Conflict(new ProblemDetails { Title = "Assessment must be completed before approval.", Status = 409 });
                if (!latestAssessment.PolicyVersion.EndsWith("POC-3", StringComparison.OrdinalIgnoreCase))
                    return Conflict(new ProblemDetails { Title = "Assessment must be refreshed before approval.", Detail = "Re-run assessment so the latest verified evidence and current policy checks are used.", Status = 409 });
                var overridePrefix = $"AssessmentKey={latestAssessment.Id};";
                var overrideRemarks = await _db.TniApplicationWorkflowEvents.AsNoTracking()
                    .Where(x => x.ApplicationId == applicationId && x.EventType == "AssessmentFindingOverridden" &&
                        x.Remarks != null && x.Remarks.StartsWith(overridePrefix))
                    .Select(x => x.Remarks).ToArrayAsync(ct);
                var unresolved = UnresolvedAdverseFindings(latestAssessment.AssessmentJson, overrideRemarks);
                if (unresolved.Length > 0)
                    return Conflict(new ProblemDetails
                    {
                        Title = "Adverse assessment findings must be resolved or overridden by HR before approval.",
                        Detail = string.Join("; ", unresolved),
                        Status = 409
                    });
            }
            switch (action)
            {
                case "Approve":
                    if (request.HrApprovedAmount is null) return BadRequest(new ProblemDetails { Title = "HR-approved amount is required", Status = 400 });
                    app.Approve(actorId, request.HrApprovedAmount.Value, request.Remarks);
                    break;
                case "Reject":
                    if (string.IsNullOrWhiteSpace(request.Reason)) return BadRequest(new ProblemDetails { Title = "Rejection reason is required", Status = 400 });
                    if (!string.Equals(request.Disposition, "Closed", StringComparison.OrdinalIgnoreCase))
                        return BadRequest(new ProblemDetails { Title = "Reject requires Disposition=Closed; use request-information for resubmittable changes", Status = 400 });
                    app.Reject(actorId, request.Reason, ClaimRejectionDisposition.Closed);
                    break;
                default:
                    var message = request.Reason ?? request.Remarks;
                    if (string.IsNullOrWhiteSpace(message)) return BadRequest(new ProblemDetails { Title = "Information request message is required", Status = 400 });
                    app.RequestInformation(actorId, message);
                    break;
            }
            var response = new { applicationId, status = app.Status.ToString(), app.HrApprovedAmount, app.ReviewerComments };
            var json = JsonSerializer.Serialize(response);
            _db.TniApplicationWorkflowEvents.Add(TniApplicationWorkflowEvent.Create(applicationId, action, from,
                app.Status.ToString(), actorId, ActorRole, request.Reason ?? request.Remarks, HttpContext.TraceIdentifier));
            _db.TniFinalDecisionJobs.Add(TniFinalDecisionJob.Create(applicationId, action));
            _db.TniDecisionIdempotencies.Add(TniDecisionIdempotency.Create(applicationId, key, hash, 200, json));
            await _db.SaveChangesAsync(ct);
            return Ok(response);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new ProblemDetails { Title = "Application changed; refresh before deciding", Status = 409 });
        }
        catch (DbUpdateException)
        {
            // A concurrent retry with the same idempotency key may have committed first.
            _db.ChangeTracker.Clear();
            var committed = await _db.TniDecisionIdempotencies.AsNoTracking()
                .SingleOrDefaultAsync(x => x.ApplicationId == applicationId && x.IdempotencyKey == key, ct);
            if (committed is not null)
                return committed.RequestHash == hash
                    ? StatusCode(committed.HttpStatusCode, JsonSerializer.Deserialize<JsonElement>(committed.ResponseJson))
                    : Conflict(new ProblemDetails { Title = "Idempotency key reused with different request", Status = 409 });
            return Conflict(new ProblemDetails { Title = "Decision could not be committed because the application changed; refresh and retry", Status = 409 });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new ProblemDetails { Title = "Invalid claim transition", Detail = ex.Message, Status = 409 });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid decision", Detail = ex.Message, Status = 400 });
        }
    }
}
