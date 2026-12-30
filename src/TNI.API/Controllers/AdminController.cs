using System.Security.Claims;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TNI.Domain.Entities;
using TNI.Domain.Policies;
using TNI.Infrastructure.Identity;
using TNI.Infrastructure.Persistence.Context;
using TNI.API.Infrastructure;
using TNI.Application.Abstractions.Email;
using TNI.Application.Admin;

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
    private readonly IAuthenticationEmailQueue _emailQueue;
    private readonly IConfiguration _configuration;

    public AdminController(TNIIntelligenceDbContext db, UserManager<ApplicationUser> users, ILogger<AdminController> logger,
        IAuthenticationEmailQueue emailQueue, IConfiguration configuration)
    { _db = db; _users = users; _logger = logger; _emailQueue = emailQueue; _configuration = configuration; }

    private string Actor => User.FindFirstValue(ClaimTypes.Email) ?? TniAdminPolicy.AdminEmail;

    private void AddAudit(string action, string details)
    {
        _db.TniAdminAuditLogs.Add(TniAdminAuditLog.Create(action, details, Actor));
        _logger.LogWarning("Admin action {Action} by {Actor}: {Details}", action, Actor, details);
    }
    private async Task AuditAsync(string action, string details, CancellationToken ct)
    { AddAudit(action, details); await _db.SaveChangesAsync(ct); }

    // ---------- Dashboard / analytics ----------
    [HttpGet("dashboard")]
    public async Task<IActionResult> Dashboard([FromQuery] int claimsPage = 1,
        [FromQuery] int auditPage = 1, [FromQuery] int pageSize = 10, CancellationToken ct = default)
    {
        claimsPage = Math.Max(1, claimsPage); auditPage = Math.Max(1, auditPage);
        pageSize = Math.Clamp(pageSize, 10, 50);
        var claims = _db.TniApplications.AsNoTracking();
        var statusCounts = await claims.GroupBy(x => x.Status)
            .Select(g => new { status = g.Key.ToString(), count = g.Count() }).ToListAsync(ct);
        var byStatus = new[] { "Draft", "Submitted", "DocumentReviewRequired", "UnderReview",
                "InformationRequested", "Approved", "Rejected" }
            .Select(status => new { status,
                count = statusCounts.FirstOrDefault(x => x.status == status)?.count ?? 0 }).ToList();
        var totalClaimed = await claims.SumAsync(x => (decimal?)x.ActualAmountPaid, ct) ?? 0m;
        var totalApproved = await claims.SumAsync(x => x.HrApprovedAmount, ct) ?? 0m;
        var since = DateTime.UtcNow.AddDays(-30);
        var trendStart = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(-5);
        var trendRows = await claims.Where(x => x.CreatedAt >= trendStart)
            .Select(x => new { x.CreatedAt, x.ActualAmountPaid, x.HrApprovedAmount }).ToListAsync(ct);
        var monthlyTrend = Enumerable.Range(0, 6).Select(offset =>
        {
            var month = trendStart.AddMonths(offset);
            var rows = trendRows.Where(x => x.CreatedAt.Year == month.Year && x.CreatedAt.Month == month.Month).ToList();
            return new { month = month.ToString("MMM yyyy", CultureInfo.InvariantCulture), claims = rows.Count,
                claimed = rows.Sum(x => x.ActualAmountPaid), approved = rows.Sum(x => x.HrApprovedAmount ?? 0m) };
        }).ToList();
        var failedJobs = await _db.TniApplicationProcessingJobs.CountAsync(x => x.Status.ToString() == "Failed", ct)
            + await _db.TniReportDispatchJobs.CountAsync(x => x.Status.ToString() == "Failed", ct)
            + await _db.TniFinalDecisionJobs.CountAsync(x => x.Status == "Failed", ct);
        var pendingClaims = byStatus.Where(x => x.status is not ("Approved" or "Rejected" or "Draft")).Sum(x => x.count);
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
            documentsTotal = await _db.TniApplicationDocuments.CountAsync(ct),
            documentsAwaitingReview = await _db.TniApplicationDocuments.CountAsync(
                x => x.IsCurrent && x.VerificationStatus.ToString() == "RequiresReview", ct),
            mailSent = await _db.TniReportEmailDeliveries.CountAsync(x => x.Status.ToString() == "Sent", ct),
            mailFailed = await _db.TniReportEmailDeliveries.CountAsync(x => x.Status.ToString() == "Failed", ct),
            jobsPending = await _db.TniApplicationProcessingJobs.CountAsync(x => x.Status.ToString() == "Pending" || x.Status.ToString() == "Processing", ct)
                + await _db.TniReportDispatchJobs.CountAsync(x => x.Status.ToString() == "Pending" || x.Status.ToString() == "Processing", ct)
                + await _db.TniFinalDecisionJobs.CountAsync(x => x.Status == "Pending" || x.Status == "Processing", ct),
            pendingClaims,
            failedJobs,
            monthlyTrend,
            alerts = new[]
            {
                new { label = "Documents awaiting HR review", count = await _db.TniApplicationDocuments.CountAsync(x => x.IsCurrent && x.VerificationStatus.ToString() == "RequiresReview", ct), href = "/admin/documents?status=RequiresReview" },
                new { label = "Failed background jobs", count = failedJobs, href = "/admin/health" },
                new { label = "Failed report emails", count = await _db.TniReportEmailDeliveries.CountAsync(x => x.Status.ToString() == "Failed", ct), href = "/admin/notifications?status=Failed" },
                new { label = "Claims awaiting decision", count = pendingClaims, href = "/admin/claims" }
            },
            recentClaimsTotal = await claims.CountAsync(ct),
            recentAuditTotal = await _db.TniAdminAuditLogs.CountAsync(ct),
            recentClaims = await claims.OrderByDescending(x => x.CreatedAt).Skip((claimsPage - 1) * pageSize).Take(pageSize)
                .Select(x => new { x.Id, x.ApplicationNumber, x.CertificationName, x.ExamCode, status = x.Status.ToString(), x.ActualAmountPaid, x.CreatedAt }).ToListAsync(ct),
            recentAudit = await _db.TniAdminAuditLogs.AsNoTracking().OrderByDescending(x => x.OccurredAtUtc).Skip((auditPage - 1) * pageSize).Take(pageSize)
                .Select(x => new { x.Action, x.Details, x.ActorEmail, x.OccurredAtUtc }).ToListAsync(ct)
        });
    }

    // ---------- Users / HR roles ----------
[HttpGet("users")]
    public async Task<IActionResult> Users([FromQuery] string? search, [FromQuery] string? role,
        [FromQuery] bool? verified, [FromQuery] bool? locked, [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25, CancellationToken ct = default)
    {
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 10, 100);
        var query = _users.Users.AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(u => u.Email!.Contains(term) || u.FullName.Contains(term) || u.EmployeeId.Contains(term));
        }
        if (verified is not null)
            query = query.Where(u => u.EmailConfirmed == verified && u.IsCompanyEmailVerified == verified);
        var now = DateTimeOffset.UtcNow;
        if (locked == true) query = query.Where(u => u.LockoutEnd != null && u.LockoutEnd > now);
        if (locked == false) query = query.Where(u => u.LockoutEnd == null || u.LockoutEnd <= now);
        if (!string.IsNullOrWhiteSpace(role))
        {
            var roleName = role.Trim();
            query = from u in query
                    join ur in _db.UserRoles on u.Id equals ur.UserId
                    join r in _db.Roles on ur.RoleId equals r.Id
                    where r.Name == roleName
                    select u;
        }
        var total = await query.CountAsync(ct);
        var list = await query.OrderBy(u => u.FullName).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var rows = new List<dynamic>();
        foreach (var u in list)
        {
            var roles = await _users.GetRolesAsync(u);
            rows.Add(new
            {
                u.Id, u.FullName, u.Email, u.EmployeeId, u.EmailConfirmed, u.IsCompanyEmailVerified,
                u.LockoutEnd, roles, isAdmin = TniAdminPolicy.IsAdminEmail(u.Email)
            });
        }
        return Ok(new { items = rows, total, page, pageSize });
    }

        public sealed record RoleRequest(bool Enabled);
    public sealed record LockRequest(bool Locked);

    [HttpPut("users/{userId:guid}/hr-reviewer")]
    public async Task<IActionResult> SetHr(Guid userId, RoleRequest request, CancellationToken ct)
    {
        var user = await _users.FindByIdAsync(userId.ToString());
        if (user is null) return NotFound();
        if (TniAdminPolicy.IsAdminEmail(user.Email)) return Conflict(new ProblemDetails { Title = "The administrator account cannot be changed here.", Status = 409 });
        if (request.Enabled && (!user.EmailConfirmed || !user.IsCompanyEmailVerified))
            return Conflict(new ProblemDetails { Title = "Verified company email is required before HR access.", Status = 409 });
        var has = await _users.IsInRoleAsync(user, "HRReviewer");
        if (has != request.Enabled)
        {
            await using var tx = await _db.Database.BeginTransactionAsync(ct);
            var result = request.Enabled ? await _users.AddToRoleAsync(user, "HRReviewer")
                                         : await _users.RemoveFromRoleAsync(user, "HRReviewer");
            if (!result.Succeeded) return Problem("Role change failed.", statusCode: 500);
            AddAudit(request.Enabled ? "GrantHrReviewer" : "RevokeHrReviewer", user.Email ?? userId.ToString());
            await _db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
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
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        await _users.SetLockoutEnabledAsync(user, true);
        await _users.SetLockoutEndDateAsync(user, request.Locked ? DateTimeOffset.UtcNow.AddYears(100) : null);
        if (!request.Locked) await _users.ResetAccessFailedCountAsync(user);
        AddAudit(request.Locked ? "LockUser" : "UnlockUser", user.Email ?? userId.ToString());
        await _db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Ok(new { userId, locked = request.Locked });
    }

    [HttpPost("users/{userId:guid}/reset-password-link")]
    public async Task<IActionResult> ResetLink(Guid userId, CancellationToken ct)
    {
        var user = await _users.FindByIdAsync(userId.ToString());
        if (user is null) return NotFound();
        if (TniAdminPolicy.IsAdminEmail(user.Email) || string.IsNullOrWhiteSpace(user.Email) || !user.EmailConfirmed)
            return Conflict(new ProblemDetails { Title = "Password reset email is available only for verified non-admin accounts.", Status = 409 });
        var token = await _users.GeneratePasswordResetTokenAsync(user);
        var origin = AuthenticationFrontendOriginResolver.Resolve(Request, _configuration);
        var link = AuthenticationLinkBuilder.Build(origin, "/reset-password", user.Id, token);
        if (!_emailQueue.TryEnqueue(new AuthenticationEmailMessage(AuthenticationEmailKind.PasswordReset, user.Email, link, Guid.NewGuid().ToString("N"))))
            return Problem("Password reset email could not be queued. Try again.", statusCode: 503);
        await AuditAsync("TriggerPasswordReset", user.Email, ct);
        return Ok(new { message = "Secure password reset email queued to the user company mailbox." });
    }

    // ---------- Claims / documents ----------
[HttpGet("claims")]
    public async Task<IActionResult> Claims([FromQuery] string? search, [FromQuery] string? status,
        [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25, CancellationToken ct = default)
    {
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 10, 100);
        var query = from a in _db.TniApplications.AsNoTracking()
                    join u in _db.Users.AsNoTracking() on a.EmployeeUserId equals u.Id into owners
                    from u in owners.DefaultIfEmpty()
                    select new { a, u };
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x => x.a.ApplicationNumber.Contains(term) || x.a.CertificationName.Contains(term)
                || x.a.ExamCode.Contains(term) || x.a.EmployeeId.Contains(term)
                || (x.u != null && ((x.u.Email != null && x.u.Email.Contains(term))
                    || x.u.FullName.Contains(term) || x.u.EmployeeId.Contains(term))));
        }
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(x => x.a.Status.ToString() == status);
        if (from is not null) query = query.Where(x => x.a.CreatedAt >= from.Value.Date);
        if (to is not null) query = query.Where(x => x.a.CreatedAt < to.Value.Date.AddDays(1));
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(x => x.a.CreatedAt).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new { x.a.Id, x.a.ApplicationNumber, x.a.EmployeeId, x.a.CertificationName, x.a.ExamCode,
                employeeName = x.u == null ? "" : x.u.FullName,
                employeeEmail = x.u == null ? "" : x.u.Email ?? "",
                status = x.a.Status.ToString(), x.a.ActualAmountPaid, x.a.HrApprovedAmount, x.a.CreatedAt, x.a.UpdatedAt }).ToListAsync(ct);
        return Ok(new { items, total, page, pageSize });
    }

    [HttpGet("documents")]
    public async Task<IActionResult> Documents([FromQuery] string? search, [FromQuery] string? type,
        [FromQuery] string? status, [FromQuery] bool? current, [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25, CancellationToken ct = default)
    {
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 10, 100);
        var query = from d in _db.TniApplicationDocuments.AsNoTracking()
                    join a in _db.TniApplications.AsNoTracking() on d.ApplicationId equals a.Id
                    select new { d, a };
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x => x.d.OriginalFileName.Contains(term) || x.a.ApplicationNumber.Contains(term)
                || x.a.EmployeeId.Contains(term) || x.a.CertificationName.Contains(term));
        }
        if (!string.IsNullOrWhiteSpace(type)) query = query.Where(x => x.d.DocumentType.ToString() == type);
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(x => x.d.VerificationStatus.ToString() == status);
        if (current is not null) query = query.Where(x => x.d.IsCurrent == current.Value);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(x => x.d.UploadedAt).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new { x.d.Id, x.d.ApplicationId, applicationNumber = x.a.ApplicationNumber,
                employeeId = x.a.EmployeeId, certificationName = x.a.CertificationName,
                type = x.d.DocumentType.ToString(), x.d.OriginalFileName, x.d.VersionNumber, x.d.IsCurrent,
                verification = x.d.VerificationStatus.ToString(), x.d.UploadedAt }).ToListAsync(ct);
        return Ok(new { items, total, page, pageSize });
    }

        [HttpPost("claims/{id:guid}/requeue-processing")]
    public async Task<IActionResult> Requeue(Guid id, CancellationToken ct)
    {
        var application = await _db.TniApplications.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (application is null) return NotFound();
        if (application.Status.ToString() is "Approved" or "Rejected" or "Draft")
            return Conflict(new ProblemDetails { Title = "Closed or draft claims cannot be requeued.", Status = 409 });
        if (await _db.TniApplicationProcessingJobs.AnyAsync(x => x.ApplicationId == id && (x.Status.ToString() == "Pending" || x.Status.ToString() == "Processing"), ct))
            return Conflict(new ProblemDetails { Title = "Claim processing is already queued or running.", Status = 409 });
        _db.TniApplicationProcessingJobs.Add(TniApplicationProcessingJob.Create(id, $"admin-requeue-{Guid.NewGuid():N}"));
        AddAudit("RequeueClaimProcessing", id.ToString()); await _db.SaveChangesAsync(ct);
        return Ok(new { message = "Claim processing requeued." });
    }

    // ---------- Notifications / email ----------
[HttpGet("mail")]
    public async Task<IActionResult> Mail([FromQuery] string? search, [FromQuery] string? status,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 25,
        [FromQuery] int dispatchPage = 1, [FromQuery] int finalPage = 1, CancellationToken ct = default)
    {
        page = Math.Max(1, page); dispatchPage = Math.Max(1, dispatchPage); finalPage = Math.Max(1, finalPage);
        pageSize = Math.Clamp(pageSize, 10, 100);
        var deliveries = _db.TniReportEmailDeliveries.AsNoTracking().AsQueryable();
        var dispatch = _db.TniReportDispatchJobs.AsNoTracking().AsQueryable();
        var final = _db.TniFinalDecisionJobs.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(status))
        {
            deliveries = deliveries.Where(x => x.Status.ToString() == status);
            dispatch = dispatch.Where(x => x.Status.ToString() == status);
            final = final.Where(x => x.Status == status);
        }
        return Ok(new
        {
            deliveries = await deliveries.OrderByDescending(x => x.CreatedAtUtc).Skip((page - 1) * pageSize).Take(pageSize)
                .Select(x => new { x.Id, x.ReportId, reportType = x.ReportType.ToString(), status = x.Status.ToString(), x.AttemptCount, x.SentAtUtc, x.CreatedAtUtc }).ToListAsync(ct),
            dispatchJobs = await (from j in dispatch
                join a in _db.TniApplications.AsNoTracking() on j.ApplicationId equals a.Id into apps
                from a in apps.DefaultIfEmpty()
                orderby j.CreatedAtUtc descending
                select new { j.Id, j.ApplicationId, applicationNumber = a == null ? "" : a.ApplicationNumber,
                    status = j.Status.ToString(), j.AttemptCount, j.NextAttemptAtUtc, j.CreatedAtUtc })
                .Skip((dispatchPage - 1) * pageSize).Take(pageSize).ToListAsync(ct),
            finalDecisionJobs = await (from j in final
                join a in _db.TniApplications.AsNoTracking() on j.ApplicationId equals a.Id into apps
                from a in apps.DefaultIfEmpty()
                orderby j.CreatedAtUtc descending
                select new { j.Id, j.ApplicationId, applicationNumber = a == null ? "" : a.ApplicationNumber,
                    j.DecisionType, status = j.Status, j.AttemptCount, j.NextAttemptAtUtc, j.CreatedAtUtc })
                .Skip((finalPage - 1) * pageSize).Take(pageSize).ToListAsync(ct),
            totalDeliveries = await deliveries.CountAsync(ct), totalDispatchJobs = await dispatch.CountAsync(ct), totalFinalDecisionJobs = await final.CountAsync(ct), page, pageSize
        });
    }

    [HttpPost("mail/dispatch/{id:guid}/retry")]
    public async Task<IActionResult> RetryDispatch(Guid id, CancellationToken ct)
    {
        var job = await _db.TniReportDispatchJobs.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (job is null) return NotFound();
        if (job.Status.ToString() is "Completed" or "Sent") return Conflict(new ProblemDetails { Title = "Completed mail jobs cannot be retried.", Status = 409 });
        try { job.Requeue(DateTime.UtcNow); }
        catch (InvalidOperationException ex) { return Conflict(new ProblemDetails { Title = ex.Message, Status = 409 }); }
        AddAudit("RetryReportDispatch", id.ToString()); await _db.SaveChangesAsync(ct);
        return Ok(new { message = "Report mail dispatch requeued." });
    }

    [HttpPost("mail/final-decision/{id:guid}/retry")]
    public async Task<IActionResult> RetryFinalDecision(Guid id, CancellationToken ct)
    {
        var job = await _db.TniFinalDecisionJobs.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (job is null) return NotFound();
        if (job.Status is "Completed" or "Sent") return Conflict(new ProblemDetails { Title = "Completed mail jobs cannot be retried.", Status = 409 });
        try { job.Requeue(DateTime.UtcNow); }
        catch (InvalidOperationException ex) { return Conflict(new ProblemDetails { Title = ex.Message, Status = 409 }); }
        AddAudit("RetryFinalDecisionMail", id.ToString()); await _db.SaveChangesAsync(ct);
        return Ok(new { message = "Final-decision mail requeued." });
    }

        // ---------- Settings: branding/logo, policy/config, notifications, Saarthi/support ----------
    private static string[] SettingKeys => AdminSettingCatalog.Keys;

    [HttpGet("settings")]
    public async Task<IActionResult> Settings(CancellationToken ct)
    {
        var saved = await _db.TniAdminSettings.AsNoTracking().ToDictionaryAsync(x => x.Key, x => x.Value, ct);
        return Ok(SettingKeys.Select(k => new { key = k, value = AdminSettingCatalog.Resolve(k, saved.GetValueOrDefault(k)) }));
    }

public sealed record SettingRequest(string Key, string Value);
    public sealed record BulkSettingsRequest(List<SettingRequest> Settings);

    [HttpPut("settings")]
    public async Task<IActionResult> SaveSetting(SettingRequest request, CancellationToken ct)
    {
        var error = ValidateSetting(request.Key, request.Value);
        if (error is not null) return BadRequest(new ProblemDetails { Title = error, Status = 400 });
        await SaveSettingCoreAsync(request, ct);
        AddAudit("UpdateSetting", $"{SettingLabel(request.Key)} = {request.Value}"); await _db.SaveChangesAsync(ct);
        return Ok(new { request.Key, request.Value });
    }

    [HttpPut("settings/bulk")]
    public async Task<IActionResult> SaveSettings(BulkSettingsRequest request, CancellationToken ct)
    {
        if (request.Settings is null || request.Settings.Count == 0)
            return BadRequest(new ProblemDetails { Title = "No settings were supplied.", Status = 400 });
        foreach (var setting in request.Settings)
        {
            var error = ValidateSetting(setting.Key, setting.Value);
            if (error is not null) return BadRequest(new ProblemDetails { Title = error, Status = 400 });
        }
        foreach (var setting in request.Settings) await SaveSettingCoreAsync(setting, ct);
        AddAudit("UpdateSettings", string.Join(", ", request.Settings.Select(x => SettingLabel(x.Key)))); await _db.SaveChangesAsync(ct);
        return Ok(new { message = "Settings saved.", count = request.Settings.Count });
    }

    [HttpDelete("settings/{prefix}")]
    public async Task<IActionResult> ResetSettings(string prefix, CancellationToken ct)
    {
        var keys = SettingKeys.Where(k => prefix == "all" || k.StartsWith(prefix + ".", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (keys.Length == 0) return BadRequest(new ProblemDetails { Title = "Unknown settings group.", Status = 400 });
        var rows = await _db.TniAdminSettings.Where(x => keys.Contains(x.Key)).ToListAsync(ct);
        _db.TniAdminSettings.RemoveRange(rows);
        AddAudit("ResetSettings", prefix == "all" ? "All settings" : SettingLabel(prefix)); await _db.SaveChangesAsync(ct);
        return Ok(new { message = "Settings reset to application defaults.", count = rows.Count });
    }

    private async Task SaveSettingCoreAsync(SettingRequest request, CancellationToken ct)
    {
        var existing = await _db.TniAdminSettings.FirstOrDefaultAsync(x => x.Key == request.Key, ct);
        if (existing is null) _db.TniAdminSettings.Add(TniAdminSetting.Create(request.Key, request.Value ?? "", Actor));
        else existing.Update(request.Value ?? "", Actor);
    }

    private static string SettingLabel(string key) => key switch
    {
        "Branding.AppName" => "Branding application name",
        "Branding.LogoUrl" => "Branding logo URL",
        "Branding.PrimaryColor" => "Branding primary colour",
        "Branding.SupportEmail" => "Branding support email",
        "Policy.ReimbursementCapInr" => "Policy reimbursement cap (INR)",
        "Policy.SubmissionWindowDays" => "Policy submission window days",
        "Policy.RetentionMonths" => "Policy retention months",
        "Notifications.HrEmail" => "Notifications HR email",
        "Notifications.FinanceEmail" => "Notifications Finance email",
        "Notifications.Enabled" => "Notifications enabled",
        "Saarthi.Enabled" => "Saarthi enabled",
        "Saarthi.WelcomeMessage" => "Saarthi welcome message",
        "Support.HrEscalationEmail" => "Support HR escalation email",
        "Support.ResponseSlaDays" => "Support response SLA days",
        _ => key.Replace(".", " ")
    };

    private static string? ValidateSetting(string key, string? value)
    {
        if (!SettingKeys.Contains(key)) return "Unknown setting key.";
        value ??= "";
        if (value.Length > 4000) return $"{SettingLabel(key)} is too long.";
        if (value.Length == 0) return null;
        return key switch
        {
            "Branding.LogoUrl" when !((value.StartsWith("/") || Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
                && value.Split('?', '#')[0].EndsWith(".webp", StringComparison.OrdinalIgnoreCase))
                => "Logo must be a WebP application path or HTTPS WebP URL.",
            "Branding.PrimaryColor" when !Regex.IsMatch(value, "^#[0-9a-fA-F]{6}$")
                => "Primary colour must be a hex colour such as #2563eb.",
            "Branding.SupportEmail" or "Notifications.HrEmail" or "Notifications.FinanceEmail" or "Support.HrEscalationEmail"
                when !Regex.IsMatch(value, "^[^@\\s]+@[^@\\s]+\\.[^@\\s]+$")
                => $"{SettingLabel(key)} must be a valid email address.",
            "Policy.ReimbursementCapInr" when !decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var cap) || cap <= 0
                => "Reimbursement cap must be a positive amount.",
            "Policy.SubmissionWindowDays" or "Policy.RetentionMonths" or "Support.ResponseSlaDays"
                when !int.TryParse(value, out var number) || number <= 0 || number > 3650
                => $"{SettingLabel(key)} must be a positive whole number.",
            "Notifications.Enabled" or "Saarthi.Enabled" when !bool.TryParse(value, out _)
                => $"{SettingLabel(key)} must be true or false.",
            _ => null
        };
    }

        // ---------- Audit / security ----------
[HttpGet("audit")]
    public async Task<IActionResult> Audit([FromQuery] string? search, [FromQuery] string? action,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 25,
        [FromQuery] int workflowPage = 1, CancellationToken ct = default)
    {
        page = Math.Max(1, page); workflowPage = Math.Max(1, workflowPage);
        pageSize = Math.Clamp(pageSize, 10, 100);
        var query = _db.TniAdminAuditLogs.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            var canonical = CanonicalAuditAction(term);
            query = query.Where(x => x.Action.Contains(term) || x.Details.Contains(term)
                || x.ActorEmail.Contains(term) || (canonical != null && x.Action == canonical));
        }
        if (!string.IsNullOrWhiteSpace(action))
        {
            var canonicalAction = CanonicalAuditAction(action) ?? action.Trim();
            query = query.Where(x => x.Action == canonicalAction);
        }
        var total = await query.CountAsync(ct);
        return Ok(new
        {
            adminAudit = await query.OrderByDescending(x => x.OccurredAtUtc).Skip((page - 1) * pageSize).Take(pageSize)
                .Select(x => new { x.Id, x.Action, x.Details, x.ActorEmail, x.OccurredAtUtc }).ToListAsync(ct),
            actions = (await _db.TniAdminAuditLogs.AsNoTracking().Select(x => x.Action).Distinct().ToListAsync(ct))
                .Union(["GrantHrReviewer", "RevokeHrReviewer", "LockUser", "UnlockUser",
                    "AdministratorBootstrap", "UpdateSettings", "ResetSettings"])
                .OrderBy(x => x).ToList(),
            workflowTotal = await _db.TniApplicationWorkflowEvents.CountAsync(ct),
            workflowEvents = await (from e in _db.TniApplicationWorkflowEvents.AsNoTracking()
                join a in _db.TniApplications.AsNoTracking() on e.ApplicationId equals a.Id into apps
                from a in apps.DefaultIfEmpty()
                orderby e.OccurredAtUtc descending
                select new { e.ApplicationId, applicationNumber = a == null ? "" : a.ApplicationNumber,
                    e.EventType, e.FromStatus, e.ToStatus, e.ActorRole, e.OccurredAtUtc })
                .Skip((workflowPage - 1) * pageSize).Take(pageSize).ToListAsync(ct),
            total, adminAuditTotal = await _db.TniAdminAuditLogs.CountAsync(ct), page, pageSize,
            adminIdentity = TniAdminPolicy.AdminEmail,
            security = new
            {
                adminGate = "TniAdmin role + hardcoded admin email (server policy)",
                selfApprovalBlocked = true,
                mailinatorTemporaryAllowance = "Remove before production"
            }
        });
    }

    private static string? CanonicalAuditAction(string? value)
    {
        var normalized = new string((value ?? "").Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        return normalized switch
        {
            "grant" or "granthr" or "granthrreviewer" or "grantHRReviewer" => "GrantHrReviewer",
            "revoke" or "removehr" or "revokehr" or "revokehrreviewer" => "RevokeHrReviewer",
            "lock" or "lockuser" => "LockUser",
            "unlock" or "unlockuser" => "UnlockUser",
            "bootstrap" or "administratorbootstrap" => "AdministratorBootstrap",
            "updatesetting" => "UpdateSetting",
            "updatesettings" => "UpdateSettings",
            "resetsettings" => "ResetSettings",
            _ => null
        };
    }

        // ---------- System health / jobs ----------
    [HttpGet("health")]
    public async Task<IActionResult> Health([FromQuery] string? status = null,
        [FromQuery] int processingPage = 1,
        [FromQuery] int dispatchPage = 1, [FromQuery] int finalPage = 1,
        [FromQuery] int pageSize = 10, CancellationToken ct = default)
    {
        processingPage = Math.Max(1, processingPage); dispatchPage = Math.Max(1, dispatchPage);
        finalPage = Math.Max(1, finalPage); pageSize = Math.Clamp(pageSize, 10, 50);
        var canConnect = await _db.Database.CanConnectAsync(ct);
        var pending = canConnect ? (await _db.Database.GetPendingMigrationsAsync(ct)).ToArray() : [];
        var processing = _db.TniApplicationProcessingJobs.AsNoTracking().AsQueryable();
        var dispatch = _db.TniReportDispatchJobs.AsNoTracking().AsQueryable();
        var final = _db.TniFinalDecisionJobs.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(status))
        {
            processing = processing.Where(x => x.Status.ToString() == status);
            dispatch = dispatch.Where(x => x.Status.ToString() == status);
            final = final.Where(x => x.Status == status);
        }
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
                .GroupBy(x => x.Status).Select(g => new { status = g.Key.ToString(), count = g.Count() }).ToListAsync(ct),
            processingTotal = await processing.CountAsync(ct),
            dispatchTotal = await dispatch.CountAsync(ct),
            finalTotal = await final.CountAsync(ct),
            recentProcessingJobs = await (from j in processing
                join a in _db.TniApplications.AsNoTracking() on j.ApplicationId equals a.Id into apps
                from a in apps.DefaultIfEmpty()
                orderby j.UpdatedAtUtc descending
                select new { j.Id, j.ApplicationId, applicationNumber = a == null ? "" : a.ApplicationNumber,
                    status = j.Status.ToString(), j.AttemptCount, j.MaxAttempts, j.ProgressPercent,
                    j.ProgressStage, j.NextAttemptAtUtc, j.UpdatedAtUtc })
                .Skip((processingPage - 1) * pageSize).Take(pageSize).ToListAsync(ct),
            recentDispatchJobs = await (from j in dispatch
                join a in _db.TniApplications.AsNoTracking() on j.ApplicationId equals a.Id into apps
                from a in apps.DefaultIfEmpty()
                orderby j.UpdatedAtUtc descending
                select new { j.Id, j.ApplicationId, applicationNumber = a == null ? "" : a.ApplicationNumber,
                    status = j.Status.ToString(), j.AttemptCount, j.NextAttemptAtUtc, j.UpdatedAtUtc })
                .Skip((dispatchPage - 1) * pageSize).Take(pageSize).ToListAsync(ct),
            recentFinalDecisionJobs = await (from j in final
                join a in _db.TniApplications.AsNoTracking() on j.ApplicationId equals a.Id into apps
                from a in apps.DefaultIfEmpty()
                orderby j.CreatedAtUtc descending
                select new { j.Id, j.ApplicationId, applicationNumber = a == null ? "" : a.ApplicationNumber,
                    j.DecisionType, j.Status, j.AttemptCount, j.NextAttemptAtUtc, j.CreatedAtUtc })
                .Skip((finalPage - 1) * pageSize).Take(pageSize).ToListAsync(ct)
        });
    }

    // ---------- Reports / exports ----------
    [HttpGet("exports/counts")]
    public async Task<IActionResult> ExportCounts([FromQuery] string? status,
        [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? role,
        [FromQuery] string? documentStatus = null, [FromQuery] string? action = null,
        CancellationToken ct = default)
    {
        var claimQuery = _db.TniApplications.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(status)) claimQuery = claimQuery.Where(x => x.Status.ToString() == status);
        if (from is not null) claimQuery = claimQuery.Where(x => x.CreatedAt >= from.Value.Date);
        if (to is not null) claimQuery = claimQuery.Where(x => x.CreatedAt < to.Value.Date.AddDays(1));
        var userQuery = _users.Users.AsQueryable();
        if (!string.IsNullOrWhiteSpace(role))
        {
            var roleName = role.Trim();
            userQuery = from u in userQuery
                        join ur in _db.UserRoles on u.Id equals ur.UserId
                        join r in _db.Roles on ur.RoleId equals r.Id
                        where r.Name == roleName
                        select u;
        }
        var documentQuery = _db.TniApplicationDocuments.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(documentStatus))
            documentQuery = documentQuery.Where(x => x.VerificationStatus.ToString() == documentStatus);
        var auditQuery = _db.TniAdminAuditLogs.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(action))
            auditQuery = auditQuery.Where(x => x.Action == (CanonicalAuditAction(action) ?? action.Trim()));
        // Counts are the rows each CSV will contain (exports cap at 5,000).
        return Ok(new
        {
            claims = Math.Min(5000, await claimQuery.CountAsync(ct)),
            users = Math.Min(5000, await userQuery.CountAsync(ct)),
            documents = Math.Min(5000, await documentQuery.CountAsync(ct)),
            audit = Math.Min(5000, await auditQuery.CountAsync(ct))
        });
    }

    [HttpGet("exports/claims.csv")]
    public async Task<IActionResult> ExportClaims([FromQuery] string? status,
        [FromQuery] DateTime? from, [FromQuery] DateTime? to, CancellationToken ct = default)
    {
        var claimQuery = _db.TniApplications.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(status)) claimQuery = claimQuery.Where(x => x.Status.ToString() == status);
        if (from is not null) claimQuery = claimQuery.Where(x => x.CreatedAt >= from.Value.Date);
        if (to is not null) claimQuery = claimQuery.Where(x => x.CreatedAt < to.Value.Date.AddDays(1));
        var rows = await claimQuery.OrderByDescending(x => x.CreatedAt).Take(5000)
            .Select(x => new { x.ApplicationNumber, x.EmployeeId, x.CertificationName, x.ExamCode, Status = x.Status.ToString(), x.ActualAmountPaid, x.HrApprovedAmount, x.CreatedAt }).ToListAsync(ct);
        var sb = new StringBuilder("ApplicationId,EmployeeId,Certification,ExamCode,Status,PaidInr,HrApprovedInr,CreatedUtc\n");
        foreach (var r in rows)
            sb.AppendLine(string.Join(",", Csv(r.ApplicationNumber), Csv(r.EmployeeId), Csv(r.CertificationName), Csv(r.ExamCode), Csv(r.Status), r.ActualAmountPaid, r.HrApprovedAmount, r.CreatedAt.ToString("O")));
        await AuditAsync("ExportClaimsCsv", $"{rows.Count} rows", ct);
        return File(Encoding.UTF8.GetBytes(sb.ToString()), "text/csv", "tni-claims.csv");
    }

    [HttpGet("exports/users.csv")]
    public async Task<IActionResult> ExportUsers([FromQuery] string? role,
        [FromQuery] bool? verified, CancellationToken ct = default)
    {
        var userQuery = _users.Users.AsQueryable();
        if (verified is not null) userQuery = userQuery.Where(u => u.EmailConfirmed == verified && u.IsCompanyEmailVerified == verified);
        var list = await userQuery.OrderBy(u => u.FullName).Take(5000).ToListAsync(ct);
        if (!string.IsNullOrWhiteSpace(role))
        {
            var filtered = new List<ApplicationUser>();
            foreach (var user in list)
                if ((await _users.GetRolesAsync(user)).Contains(role, StringComparer.OrdinalIgnoreCase)) filtered.Add(user);
            list = filtered;
        }
        var sb = new StringBuilder("FullName,Email,EmployeeId,EmailConfirmed,Roles\n");
        foreach (var u in list)
            sb.AppendLine(string.Join(",", Csv(u.FullName), Csv(u.Email), Csv(u.EmployeeId), u.EmailConfirmed, Csv(string.Join(";", await _users.GetRolesAsync(u)))));
        await AuditAsync("ExportUsersCsv", $"{list.Count} rows", ct);
        return File(Encoding.UTF8.GetBytes(sb.ToString()), "text/csv", "tni-users.csv");
    }

    [HttpGet("exports/documents.csv")]
    public async Task<IActionResult> ExportDocuments([FromQuery] string? status, CancellationToken ct = default)
    {
        var query = from d in _db.TniApplicationDocuments.AsNoTracking()
                    join a in _db.TniApplications.AsNoTracking() on d.ApplicationId equals a.Id
                    select new { d, a };
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(x => x.d.VerificationStatus.ToString() == status);
        var rows = await query.OrderByDescending(x => x.d.UploadedAt).Take(5000)
            .Select(x => new { x.a.ApplicationNumber, x.a.EmployeeId, Type = x.d.DocumentType.ToString(),
                x.d.OriginalFileName, x.d.VersionNumber, x.d.IsCurrent,
                Verification = x.d.VerificationStatus.ToString(), x.d.UploadedAt }).ToListAsync(ct);
        var sb = new StringBuilder("ApplicationId,EmployeeId,DocumentType,FileName,Version,Current,Verification,UploadedUtc\n");
        foreach (var r in rows)
            sb.AppendLine(string.Join(",", Csv(r.ApplicationNumber), Csv(r.EmployeeId), Csv(r.Type), Csv(r.OriginalFileName), r.VersionNumber, r.IsCurrent, Csv(r.Verification), r.UploadedAt.ToString("O")));
        await AuditAsync("ExportDocumentsCsv", $"{rows.Count} rows", ct);
        return File(Encoding.UTF8.GetBytes(sb.ToString()), "text/csv", "tni-documents.csv");
    }

    [HttpGet("exports/audit.csv")]
    public async Task<IActionResult> ExportAudit([FromQuery] string? action, [FromQuery] string? search = null, CancellationToken ct = default)
    {
        var query = _db.TniAdminAuditLogs.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            var canonical = CanonicalAuditAction(term);
            query = query.Where(x => x.Action.Contains(term) || x.Details.Contains(term)
                || x.ActorEmail.Contains(term) || (canonical != null && x.Action == canonical));
        }
        if (!string.IsNullOrWhiteSpace(action))
            query = query.Where(x => x.Action == (CanonicalAuditAction(action) ?? action.Trim()));
        var rows = await query.OrderByDescending(x => x.OccurredAtUtc).Take(5000).ToListAsync(ct);
        var sb = new StringBuilder("OccurredUtc,Actor,Action,Details\n");
        foreach (var r in rows)
            sb.AppendLine(string.Join(",", r.OccurredAtUtc.ToString("O"), Csv(r.ActorEmail), Csv(r.Action), Csv(r.Details)));
        await AuditAsync("ExportAuditCsv", $"{rows.Count} rows", ct);
        return File(Encoding.UTF8.GetBytes(sb.ToString()), "text/csv", "tni-admin-audit.csv");
    }

    private static string Csv(string? value)
    {
        var safe = value ?? "";
        if (safe.Length > 0 && "=+-@\t\r".Contains(safe[0])) safe = "'" + safe;
        return "\"" + safe.Replace("\"", "\"\"") + "\"";
    }
}
