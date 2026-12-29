using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TNI.Application.Abstractions.Persistence;
using TNI.Application.Features.Applications.Queries.GetEmployeeReviewStatus;
using TNI.Domain.Enums;
using TNI.Infrastructure.Persistence.Context;

namespace TNI.API.Controllers;

[ApiController]
[Authorize]
[Route("api/applications/{applicationId:guid}/review-status")]
public sealed class EmployeeReviewStatusController(
    ISender sender,
    IConfiguration configuration,
    TNIIntelligenceDbContext db,
    ITniReportDispatchJobRepository dispatchJobs,
    ILogger<EmployeeReviewStatusController> logger) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(EmployeeReviewStatus), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid applicationId, CancellationToken ct)
    {
        var traceId = HttpContext.TraceIdentifier;
        var result = await sender.Send(new GetEmployeeReviewStatusQuery(applicationId, traceId), ct);
        if (result is null) return NotFound();
        return Ok(result with { DispatchWorkerEnabled = WorkerEnabled() });
    }

    /// <summary>
    /// Manual Refresh recovery: safely requeues report/mail dispatch when it
    /// is missing, pending, failed, or owned by a stale worker lease. Already
    /// sent mail is never resent; a fresh Processing lease is left alone.
    /// </summary>
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh(Guid applicationId, CancellationToken ct)
    {
        var actorId = Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var parsed)
            ? parsed : (Guid?)null;
        if (actorId is null) return Unauthorized();

        var application = await db.TniApplications.AsNoTracking()
            .Where(x => x.Id == applicationId)
            .Select(x => new { x.EmployeeUserId })
            .SingleOrDefaultAsync(ct);
        if (application is null || application.EmployeeUserId != actorId) return NotFound();

        var assessmentId = await db.TniApplicationAssessments.AsNoTracking()
            .Where(x => x.ApplicationId == applicationId)
            .OrderByDescending(x => x.AssessedAt)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync(ct);
        if (assessmentId is null)
        {
            logger.LogInformation(
                "Claim status refresh requested before assessment; mail dispatch not queued yet. ApplicationId={ApplicationId} ActorUserId={ActorUserId} WorkerEnabled={WorkerEnabled}",
                applicationId, actorId, WorkerEnabled());
            return Accepted(new
            {
                applicationId,
                status = "AssessmentPending",
                workerEnabled = WorkerEnabled(),
                message = "Assessment is not complete yet, so report mail is not queued. Assessment waits until all documents are analysed."
            });
        }

        var reportIds = await db.TniApplicationReports.AsNoTracking()
            .Where(x => x.AssessmentId == assessmentId)
            .Select(x => x.Id)
            .ToArrayAsync(ct);
        var deliveries = await db.TniReportEmailDeliveries.AsNoTracking()
            .Where(x => reportIds.Contains(x.ReportId))
            .Select(x => x.Status)
            .ToArrayAsync(ct);
        if (deliveries.Length > 0 && deliveries.All(x => x == TniReportEmailDeliveryStatus.Sent))
        {
            logger.LogInformation(
                "Claim status refresh requested but mail is already sent; no resend queued. ApplicationId={ApplicationId} AssessmentId={AssessmentId} ActorUserId={ActorUserId}",
                applicationId, assessmentId, actorId);
            return Accepted(new
            {
                applicationId,
                status = "Mail Sent",
                workerEnabled = WorkerEnabled(),
                message = "Mail Sent. Refresh did not resend already-sent mail."
            });
        }

        var before = await dispatchJobs.GetByAssessmentIdAsync(assessmentId.Value, ct);
        var job = await dispatchJobs.RequeueAsync(assessmentId.Value, applicationId, ct);
        var workerEnabled = WorkerEnabled();
        if (!workerEnabled)
        {
            logger.LogWarning(
                "Claim mail requeued by Refresh but dispatch worker is DISABLED, so it will stay queued. " +
                "Set ReportDispatch:Enabled=true in Azure App Configuration (overrides appsettings.json) and restart the API. " +
                "ApplicationId={ApplicationId} AssessmentId={AssessmentId} DispatchJobId={DispatchJobId} PreviousStatus={PreviousStatus} DispatchStatus={DispatchStatus} ActorUserId={ActorUserId}",
                applicationId, assessmentId, job.Id, before?.Status.ToString() ?? "NotQueued", job.Status, actorId);
        }
        else
        {
            logger.LogInformation(
                "Claim mail requeued by Refresh. ApplicationId={ApplicationId} AssessmentId={AssessmentId} DispatchJobId={DispatchJobId} PreviousStatus={PreviousStatus} DispatchStatus={DispatchStatus} Attempt={Attempt} NextAttemptAtUtc={NextAttemptAtUtc} ActorUserId={ActorUserId}",
                applicationId, assessmentId, job.Id, before?.Status.ToString() ?? "NotQueued",
                job.Status, job.AttemptCount, job.NextAttemptAtUtc, actorId);
        }

        return Accepted(new
        {
            applicationId,
            assessmentId,
            status = job.Status == TniReportDispatchStatus.Processing ? "MailProcessing" : "MailRequeued",
            dispatchStatus = job.Status.ToString(),
            dispatchAttemptCount = job.AttemptCount,
            dispatchNextAttemptAtUtc = job.NextAttemptAtUtc,
            dispatchLastErrorCode = job.LastErrorCode,
            workerEnabled,
            message = !workerEnabled
                ? "Mail is queued, but the dispatch worker is disabled. Set ReportDispatch:Enabled=true and restart the API."
                : job.Status == TniReportDispatchStatus.Processing
                    ? "Mail is already processing in the background."
                    : "Mail dispatch requeued and will be picked up by the background worker."
        });
    }

    private bool WorkerEnabled() =>
        configuration.GetValue<bool?>("ReportDispatch:Enabled") ?? true;
}
