using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TNI.Domain.Entities;
using TNI.Domain.Policies;
using TNI.Infrastructure.Identity;
using TNI.Infrastructure.Persistence.Context;

namespace TNI.API.Controllers;

/// <summary>Enterprise administration. Same login as everyone; only the hardcoded
/// admin email passes the TniAdminOnly policy (role + email, server enforced).</summary>
[ApiController]
[Route("api/admin")]
[Authorize(Policy = TniAdminPolicy.AuthorizationPolicy)]
public sealed class AdminController : ControllerBase
{
    private readonly TNIIntelligenceDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly ILogger<AdminController> _logger;

    public AdminController(TNIIntelligenceDbContext db, UserManager<ApplicationUser> users, ILogger<AdminController> logger)
    { _db = db; _users = users; _logger = logger; }

    private string Actor => User.FindFirstValue(ClaimTypes.Email) ?? TniAdminPolicy.AdminEmail;

    private async Task AuditAsync(string action, string details, CancellationToken ct)
    {
        _db.TniAdminAuditLogs.Add(TniAdminAuditLog.Create(action, details, Actor));
        await _db.SaveChangesAsync(ct);
        _logger.LogWarning("Admin action {Action} by {Actor}: {Details}", action, Actor, details);
    }

    // ---------- Dashboard / analytics ----------
    [HttpGet("dashboard")]
    public async Task<IActionResult> Dashboard(CancellationToken ct)
    {
        var claims = _db.TniApplications.AsNoTracking();
        var byStatus = await claims.GroupBy(x => x.Status)
            .Select(g => new { status = g.Key.ToString(), count = g.Count() }).ToListAsync(ct);
        var totalClaimed = await claims.SumAsync(x => (decimal?)x.ActualAmountPaid, ct) ?? 0m;
        var totalApproved = await claims.SumAsync(x => x.HrApprovedAmount, ct) ?? 0m;
        var since = DateTime.UtcNow.AddDays(-30);
        return Ok(new
        {
            users = await _users.Users.CountAsync(ct),
            hrReviewers = (await _users.GetUsersInRoleAsync("HRReviewer")).Count,
            claimsTotal = await claims.CountAsync(ct),
            claimsLast30Days = await claims.CountAsync(x => x.CreatedAt >= since, ct),
            byStatus,
            totalClaimed,
            totalApproved,
            documents = await _db.TniApplicationDocuments.CountAsync(x => x.IsCurrent, ct),
            documentsAwaitingReview = await _db.TniApplicationDocuments.CountAsync(
                x => x.IsCurrent && x.VerificationStatus.ToString() == "RequiresReview", ct),
            mailSent = await _db.TniReportEmailDeliveries.CountAsync(x => x.Status.ToString() == "Sent", ct),
            mailFailed = await _db.TniReportEmailDeliveries.CountAsync(x => x.Status.ToString() == "Failed", ct),
            jobsPending = await _db.TniApplicationProcessingJobs.CountAsync(x => x.Status.ToString() != "Completed", ct),
            recentClaims = await claims.OrderByDescending(x => x.CreatedAt).Take(10)
                .Select(x => new { x.Id, x.ApplicationNumber, x.CertificationName, x.ExamCode, status = x.Status.ToString(), x.ActualAmountPaid, x.CreatedAt }).ToListAsync(ct),
            recentAudit = await _db.TniAdminAuditLogs.AsNoTracking().OrderByDescending(x => x.OccurredAtUtc).Take(10)
                .Select(x => new { x.Action, x.Details, x.ActorEmail, x.OccurredAtUtc }).ToListAsync(ct)
        });
    }

    // ---------- Users / HR roles ----------
    [HttpGet("users")]
    public async Task<IActionResult> Users([FromQuery] string? search, CancellationToken ct)
    {
        var query = _users.Users.AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(u => u.Email!.Contains(term) || u.FullName.Contains(term) || u.EmployeeId.Contains(term));
        }
        var list = await query.OrderBy(u => u.FullName).Take(200).ToListAsync(ct);
        var rows = new List<object>();
        foreach (var u in list)
            rows.Add(new
            {
                u.Id, u.FullName, u.Email, u.EmployeeId, u.EmailConfirmed, u.IsCompanyEmailVerified,
                u.LockoutEnd, roles = await _users.GetRolesAsync(u),
                isAdmin = TniAdminPolicy.IsAdminEmail(u.Email)
            });
        return Ok(rows);
    }

    public sealed record RoleRequest(bool Enabled);
    public sealed record LockRequest(bool Locked);

    [HttpPut("users/{userId:guid}/hr-reviewer")]
    public async Task<IActionResult> SetHr(Guid userId, RoleRequest request, CancellationToken ct)
    {
        var user = await _users.FindByIdAsync(userId.ToString());
        if (user is null) return NotFound();
        if (request.Enabled && (!user.EmailConfirmed || !user.IsCompanyEmailVerified))
            return Conflict(new ProblemDetails { Title = "Verified company email is required before HR access.", Status = 409 });
        var has = await _users.IsInRoleAsync(user, "HRReviewer");
        if (has != request.Enabled)
        {
            var result = request.Enabled ? await _users.AddToRoleAsync(user, "HRReviewer")
                                         : await _users.RemoveFromRoleAsync(user, "HRReviewer");
            if (!result.Succeeded) return Problem("Role change failed.", statusCode: 500);
            await AuditAsync(request.Enabled ? "GrantHrReviewer" : "RevokeHrReviewer", user.Email ?? userId.ToString(), ct);
        }
        return Ok(new { userId, hrReviewer = request.Enabled });
    }

    [HttpPut("users/{userId:guid}/lock")]
    public async Task<IActionResult> SetLock(Guid userId, LockRequest request, CancellationToken ct)
    {
        var user = await _users.FindByIdAsync(userId.ToString());
        if (user is null) return NotFound();
        if (TniAdminPolicy.IsAdminEmail(user.Email))
            return Conflict(new ProblemDetails { Title = "The administrator account cannot be locked.", Status = 409 });
        await _users.SetLockoutEnabledAsync(user, true);
        await _users.SetLockoutEndDateAsync(user, request.Locked ? DateTimeOffset.UtcNow.AddYears(100) : null);
        if (!request.Locked) await _users.ResetAccessFailedCountAsync(user);
        await AuditAsync(request.Locked ? "LockUser" : "UnlockUser", user.Email ?? userId.ToString(), ct);
        return Ok(new { userId, locked = request.Locked });
    }

    [HttpPost("users/{userId:guid}/reset-password-link")]
    public async Task<IActionResult> ResetLink(Guid userId, CancellationToken ct)
    {
        var user = await _users.FindByIdAsync(userId.ToString());
        if (user is null) return NotFound();
        // Token is generated but never returned to the browser; the user uses the
        // normal forgot-password email flow. This only audits the admin trigger.
        _ = await _users.GeneratePasswordResetTokenAsync(user);
        await AuditAsync("TriggerPasswordReset", user.Email ?? userId.ToString(), ct);
        return Ok(new { message = "Ask the user to use Forgot password; a secure reset email will be sent to their company mailbox." });
    }

    // ---------- Claims / documents ----------
    [HttpGet("claims")]
    public async Task<IActionResult> Claims([FromQuery] string? search, [FromQuery] string? status, CancellationToken ct)
    {
        var query = _db.TniApplications.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x => x.ApplicationNumber.Contains(term) || x.CertificationName.Contains(term)
                || x.ExamCode.Contains(term) || x.EmployeeId.Contains(term));
        }
        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(x => x.Status.ToString() == status);
        return Ok(await query.OrderByDescending(x => x.CreatedAt).Take(200)
            .Select(x => new { x.Id, x.ApplicationNumber, x.EmployeeId, x.CertificationName, x.ExamCode,
                status = x.Status.ToString(), x.ActualAmountPaid, x.HrApprovedAmount, x.CreatedAt, x.UpdatedAt }).ToListAsync(ct));
    }

    [HttpGet("documents")]
    public async Task<IActionResult> Documents(CancellationToken ct) =>
        Ok(await _db.TniApplicationDocuments.AsNoTracking().OrderByDescending(x => x.UploadedAt).Take(200)
            .Select(x => new { x.Id, x.ApplicationId, type = x.DocumentType.ToString(), x.OriginalFileName,
                x.VersionNumber, x.IsCurrent, verification = x.VerificationStatus.ToString(), x.UploadedAt }).ToListAsync(ct));

    [HttpPost("claims/{id:guid}/requeue-processing")]
    public async Task<IActionResult> Requeue(Guid id, CancellationToken ct)
    {
        if (!await _db.TniApplications.AnyAsync(x => x.Id == id, ct)) return NotFound();
        _db.TniApplicationProcessingJobs.Add(TniApplicationProcessingJob.Create(id, $"admin-requeue-{Guid.NewGuid():N}"));
        await _db.SaveChangesAsync(ct);
        await AuditAsync("RequeueClaimProcessing", id.ToString(), ct);
        return Ok(new { message = "Claim processing requeued." });
    }

    // ---------- Notifications / email ----------
    [HttpGet("mail")]
    public async Task<IActionResult> Mail(CancellationToken ct) => Ok(new
    {
        deliveries = await _db.TniReportEmailDeliveries.AsNoTracking().OrderByDescending(x => x.CreatedAtUtc).Take(100)
            .Select(x => new { x.Id, x.ReportId, reportType = x.ReportType.ToString(), status = x.Status.ToString(), x.AttemptCount, x.SentAtUtc, x.CreatedAtUtc }).ToListAsync(ct),
        dispatchJobs = await _db.TniReportDispatchJobs.AsNoTracking().OrderByDescending(x => x.CreatedAtUtc).Take(50)
            .Select(x => new { x.Id, x.ApplicationId, status = x.Status.ToString(), x.AttemptCount, x.NextAttemptAtUtc }).ToListAsync(ct),
        finalDecisionJobs = await _db.TniFinalDecisionJobs.AsNoTracking().OrderByDescending(x => x.CreatedAtUtc).Take(50)
            .Select(x => new { x.Id, x.ApplicationId, status = x.Status.ToString(), x.AttemptCount }).ToListAsync(ct)
    });

    // ---------- Settings: branding/logo, policy/config, notifications, Saarthi/support ----------
    private static readonly string[] SettingKeys =
    [
        "Branding.AppName", "Branding.LogoUrl", "Branding.PrimaryColor", "Branding.SupportEmail",
        "Policy.ReimbursementCapInr", "Policy.SubmissionWindowDays", "Policy.RetentionMonths",
        "Notifications.HrEmail", "Notifications.FinanceEmail", "Notifications.Enabled",
        "Saarthi.Enabled", "Saarthi.WelcomeMessage", "Support.HrEscalationEmail", "Support.ResponseSlaDays"
    ];

    [HttpGet("settings")]
    public async Task<IActionResult> Settings(CancellationToken ct)
    {
        var saved = await _db.TniAdminSettings.AsNoTracking().ToDictionaryAsync(x => x.Key, x => x.Value, ct);
        return Ok(SettingKeys.Select(k => new { key = k, value = saved.GetValueOrDefault(k, "") }));
    }

    public sealed record SettingRequest(string Key, string Value);

    [HttpPut("settings")]
    public async Task<IActionResult> SaveSetting(SettingRequest request, CancellationToken ct)
    {
        if (!SettingKeys.Contains(request.Key))
            return BadRequest(new ProblemDetails { Title = "Unknown setting key.", Status = 400 });
        if ((request.Value?.Length ?? 0) > 4000)
            return BadRequest(new ProblemDetails { Title = "Setting value is too long.", Status = 400 });
        var existing = await _db.TniAdminSettings.FirstOrDefaultAsync(x => x.Key == request.Key, ct);
        if (existing is null) _db.TniAdminSettings.Add(TniAdminSetting.Create(request.Key, request.Value ?? "", Actor));
        else existing.Update(request.Value ?? "", Actor);
        await _db.SaveChangesAsync(ct);
        await AuditAsync("UpdateSetting", $"{request.Key} = {request.Value}", ct);
        return Ok(new { request.Key, request.Value });
    }

    // ---------- Audit / security ----------
    [HttpGet("audit")]
    public async Task<IActionResult> Audit(CancellationToken ct) => Ok(new
    {
        adminAudit = await _db.TniAdminAuditLogs.AsNoTracking().OrderByDescending(x => x.OccurredAtUtc).Take(200)
            .Select(x => new { x.Action, x.Details, x.ActorEmail, x.OccurredAtUtc }).ToListAsync(ct),
        workflowEvents = await _db.TniApplicationWorkflowEvents.AsNoTracking().OrderByDescending(x => x.OccurredAtUtc).Take(100)
            .Select(x => new { x.ApplicationId, x.EventType, x.FromStatus, x.ToStatus, x.ActorRole, x.OccurredAtUtc }).ToListAsync(ct),
        adminIdentity = TniAdminPolicy.AdminEmail,
        security = new
        {
            adminGate = "TniAdmin role + hardcoded admin email (server policy)",
            selfApprovalBlocked = true,
            mailinatorTemporaryAllowance = "Remove before production"
        }
    });

    // ---------- System health / jobs ----------
    [HttpGet("health")]
    public async Task<IActionResult> Health(CancellationToken ct)
    {
        var canConnect = await _db.Database.CanConnectAsync(ct);
        var pending = canConnect ? (await _db.Database.GetPendingMigrationsAsync(ct)).ToArray() : [];
        return Ok(new
        {
            database = canConnect ? "Connected" : "Unavailable",
            pendingMigrations = pending,
            serverTimeUtc = DateTime.UtcNow,
            processingJobs = await _db.TniApplicationProcessingJobs.AsNoTracking()
                .GroupBy(x => x.Status).Select(g => new { status = g.Key.ToString(), count = g.Count() }).ToListAsync(ct),
            dispatchJobs = await _db.TniReportDispatchJobs.AsNoTracking()
                .GroupBy(x => x.Status).Select(g => new { status = g.Key.ToString(), count = g.Count() }).ToListAsync(ct),
            finalDecisionJobs = await _db.TniFinalDecisionJobs.AsNoTracking()
                .GroupBy(x => x.Status).Select(g => new { status = g.Key.ToString(), count = g.Count() }).ToListAsync(ct)
        });
    }

    // ---------- Reports / exports ----------
    [HttpGet("exports/claims.csv")]
    public async Task<IActionResult> ExportClaims(CancellationToken ct)
    {
        var rows = await _db.TniApplications.AsNoTracking().OrderByDescending(x => x.CreatedAt).Take(5000)
            .Select(x => new { x.ApplicationNumber, x.EmployeeId, x.CertificationName, x.ExamCode, Status = x.Status.ToString(), x.ActualAmountPaid, x.HrApprovedAmount, x.CreatedAt }).ToListAsync(ct);
        var sb = new StringBuilder("ApplicationId,EmployeeId,Certification,ExamCode,Status,PaidInr,HrApprovedInr,CreatedUtc\n");
        foreach (var r in rows)
            sb.AppendLine(string.Join(",", Csv(r.ApplicationNumber), Csv(r.EmployeeId), Csv(r.CertificationName), Csv(r.ExamCode), Csv(r.Status), r.ActualAmountPaid, r.HrApprovedAmount, r.CreatedAt.ToString("O")));
        await AuditAsync("ExportClaimsCsv", $"{rows.Count} rows", ct);
        return File(Encoding.UTF8.GetBytes(sb.ToString()), "text/csv", "tni-claims.csv");
    }

    [HttpGet("exports/users.csv")]
    public async Task<IActionResult> ExportUsers(CancellationToken ct)
    {
        var list = await _users.Users.OrderBy(u => u.FullName).Take(5000).ToListAsync(ct);
        var sb = new StringBuilder("FullName,Email,EmployeeId,EmailConfirmed,Roles\n");
        foreach (var u in list)
            sb.AppendLine(string.Join(",", Csv(u.FullName), Csv(u.Email), Csv(u.EmployeeId), u.EmailConfirmed, Csv(string.Join(";", await _users.GetRolesAsync(u)))));
        await AuditAsync("ExportUsersCsv", $"{list.Count} rows", ct);
        return File(Encoding.UTF8.GetBytes(sb.ToString()), "text/csv", "tni-users.csv");
    }

    private static string Csv(string? value) => "\"" + (value ?? "").Replace("\"", "\"\"") + "\"";
}
