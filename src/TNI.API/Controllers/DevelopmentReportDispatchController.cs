using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TNI.Domain.Enums;
using TNI.Infrastructure.Configuration;
using TNI.Infrastructure.Persistence.Context;

namespace TNI.API.Controllers;

[ApiController]
[Authorize]
[Route("api/development/report-dispatch")]
public sealed class DevelopmentReportDispatchController(
    IHostEnvironment environment,
    TNIIntelligenceDbContext db,
    TNI.Application.Abstractions.Reports.IReportDispatchQueue queue,
    ILogger<DevelopmentReportDispatchController> logger,
    IOptions<ReportDispatchOptions> dispatchOptions,
    IConfiguration configuration) : ControllerBase
{
    [HttpPost("{assessmentId:guid}")]
    public async Task<IActionResult> Queue(Guid assessmentId, CancellationToken ct)
    {
        if (!environment.IsDevelopment()) return NotFound();
        var applicationId = await db.TniApplicationAssessments.AsNoTracking()
            .Where(x => x.Id == assessmentId)
            .Select(x => (Guid?)x.ApplicationId).SingleOrDefaultAsync(ct);
        if (applicationId is null) return NotFound();

        var ownerId = await db.TniApplications.AsNoTracking()
            .Where(x => x.Id == applicationId)
            .Select(x => x.EmployeeUserId).SingleAsync(ct);
        if (!CanAccess(ownerId)) return Forbid();

        await queue.EnqueueAsync(assessmentId, applicationId.Value, ct);
        logger.LogWarning("Development report dispatch manually queued. AssessmentId={AssessmentId} ActorUserId={ActorUserId}",
            assessmentId, User.FindFirstValue(ClaimTypes.NameIdentifier));

        var job = await db.TniReportDispatchJobs.AsNoTracking()
            .Where(x => x.AssessmentId == assessmentId)
            .Select(x => new { x.Id, Status = x.Status.ToString(), x.AttemptCount, x.NextAttemptAtUtc })
            .SingleAsync(ct);
        return Accepted(new
        {
            assessmentId,
            dispatchJobId = job.Id,
            status = job.Status,
            job.AttemptCount,
            job.NextAttemptAtUtc,
            workerEnabled = dispatchOptions.Value.Enabled,
            message = "Queued only. This response does not confirm report generation or email delivery."
        });
    }

    [HttpGet("{assessmentId:guid}")]
    public async Task<IActionResult> Status(Guid assessmentId, CancellationToken ct)
    {
        if (!environment.IsDevelopment()) return NotFound();
        var applicationId = await db.TniApplicationAssessments.AsNoTracking()
            .Where(x => x.Id == assessmentId)
            .Select(x => (Guid?)x.ApplicationId).SingleOrDefaultAsync(ct);
        if (applicationId is null) return NotFound();
        var ownerId = await db.TniApplications.AsNoTracking()
            .Where(x => x.Id == applicationId)
            .Select(x => x.EmployeeUserId).SingleAsync(ct);
        if (!CanAccess(ownerId)) return Forbid();

        var job = await db.TniReportDispatchJobs.AsNoTracking()
            .Where(x => x.AssessmentId == assessmentId)
            .Select(x => new { x.Id, Status = x.Status.ToString(), x.AttemptCount, x.NextAttemptAtUtc, x.UpdatedAtUtc, x.CompletedAtUtc, x.LastErrorCode })
            .SingleOrDefaultAsync(ct);
        var generations = await db.TniReportGenerations.AsNoTracking()
            .Where(x => x.AssessmentId == assessmentId)
            .Select(x => new { ReportType = x.ReportType.ToString(), Status = x.Status.ToString(), x.AttemptCount, x.LastErrorCode })
            .ToListAsync(ct);
        var reportIds = await db.TniApplicationReports.AsNoTracking()
            .Where(x => x.AssessmentId == assessmentId).Select(x => x.Id).ToListAsync(ct);
        var deliveries = await db.TniReportEmailDeliveries.AsNoTracking()
            .Where(x => reportIds.Contains(x.ReportId))
            .Select(x => new { ReportType = x.ReportType.ToString(), Status = x.Status.ToString(), x.RecipientEmail, x.RecipientUserId, x.AttemptCount, x.LastErrorCode, x.SentAtUtc })
            .ToListAsync(ct);

        var configuredHrEmail = configuration["ReportEmail:HrEmail"]?.Trim();
        var hasValidHrEmail = System.Net.Mail.MailAddress.TryCreate(
            configuredHrEmail,
            out var parsedHrEmail);
        var hrEmail = hasValidHrEmail ? parsedHrEmail!.Address : null;
        var hrIdentityLinked = false;
        if (hrEmail is not null)
        {
            var normalizedHrEmail = hrEmail.ToUpperInvariant();
            hrIdentityLinked = await db.Users.AsNoTracking().AnyAsync(
                x => x.NormalizedEmail == normalizedHrEmail,
                ct);
        }

        return Ok(new
        {
            assessmentId,
            workerEnabled = dispatchOptions.Value.Enabled,
            job,
            generations,
            deliveries,
            hrRecipientDiagnostic = new
            {
                configuredEmail = hrEmail,
                identityUserLinked = hrIdentityLinked,
                status = hrEmail is null ? "NotConfigured" : "ConfiguredRecipient"
            }
        });
    }

    [HttpPost("{assessmentId:guid}/retry")]
    public async Task<IActionResult> Retry(Guid assessmentId, CancellationToken ct)
    {
        if (!environment.IsDevelopment()) return NotFound();
        var appId = await db.TniApplicationAssessments.AsNoTracking()
            .Where(x => x.Id == assessmentId).Select(x => (Guid?)x.ApplicationId).SingleOrDefaultAsync(ct);
        if (appId is null) return NotFound();
        var ownerId = await db.TniApplications.AsNoTracking()
            .Where(x => x.Id == appId).Select(x => x.EmployeeUserId).SingleAsync(ct);
        if (!CanAccess(ownerId)) return Forbid();

        var job = await db.TniReportDispatchJobs.SingleOrDefaultAsync(x => x.AssessmentId == assessmentId, ct);
        if (job is null) return NotFound();
        if (job.Status.ToString() != "Failed")
            return Conflict(new { message = "Only Failed dispatch jobs can be retried.", status = job.Status.ToString() });

        var reportIds = await db.TniApplicationReports.Where(x => x.AssessmentId == assessmentId)
            .Select(x => x.Id).ToListAsync(ct);
        var now = DateTime.UtcNow;
        await db.TniReportEmailDeliveries
            .Where(x => reportIds.Contains(x.ReportId) && x.Status == TniReportEmailDeliveryStatus.Failed)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, TniReportEmailDeliveryStatus.Pending)
                .SetProperty(x => x.AttemptCount, 0)
                .SetProperty(x => x.LastErrorCode, (string?)null)
                .SetProperty(x => x.UpdatedAtUtc, now), ct);
        await db.TniReportDispatchJobs
            .Where(x => x.Id == job.Id)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, TniReportDispatchStatus.Pending)
                .SetProperty(x => x.AttemptCount, 0)
                .SetProperty(x => x.LastErrorCode, (string?)null)
                .SetProperty(x => x.NextAttemptAtUtc, now)
                .SetProperty(x => x.CompletedAtUtc, (DateTime?)null)
                .SetProperty(x => x.UpdatedAtUtc, now), ct);

        logger.LogWarning("Development report dispatch retry requested. AssessmentId={AssessmentId} ActorUserId={ActorUserId}",
            assessmentId, User.FindFirstValue(ClaimTypes.NameIdentifier));
        return Accepted(new { assessmentId, status = "RetryQueued", message = "Failed delivery rows and dispatch job reset; already-Sent rows were preserved." });
    }

    private bool CanAccess(Guid ownerId)
    {
        if (User.IsInRole("Admin") || User.IsInRole("Administrator")) return true;
        return Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) && id == ownerId;
    }
}
