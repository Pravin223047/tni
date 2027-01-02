using System.Security.Claims;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Collections.Concurrent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TNI.Domain.Entities;
using TNI.Domain.Enums;
using Microsoft.Extensions.Caching.Memory;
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
    private readonly IMemoryCache _cache;
    // One in-flight aggregate build per cache key: concurrent cold
    // dashboard loads (multiple circuits/tabs) share a single build
    // instead of stampeding the database with duplicate aggregates.
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> DashboardGates = new();

    public AdminController(TNIIntelligenceDbContext db, UserManager<ApplicationUser> users, ILogger<AdminController> logger,
        IAuthenticationEmailQueue emailQueue, IConfiguration configuration, IMemoryCache cache)
    { _db = db; _users = users; _logger = logger; _emailQueue = emailQueue; _configuration = configuration; _cache = cache; }

    // Empty query values (verified=&locked=&from=&to=) must mean "no
    // filter", not a model-binding failure that blanks the page.
    private static bool? ParseBool(string? value) =>
        bool.TryParse(value, out var parsed) ? parsed : null;
    private static DateTime? ParseDate(string? value) =>
        DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ? parsed : null;
    private static TEnum? ParseEnum<TEnum>(string? value) where TEnum : struct, Enum =>
        Enum.TryParse<TEnum>(value, ignoreCase: true, out var parsed) ? parsed : null;

    // One query for every listed user's roles (was GetRolesAsync per row).
    private async Task<Dictionary<Guid, List<string>>> RolesForUsersAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken ct)
    {
        if (userIds.Count == 0) return [];
        var rows = await (from ur in _db.UserRoles.AsNoTracking()
                          join r in _db.Roles.AsNoTracking() on ur.RoleId equals r.Id
                          where userIds.Contains(ur.UserId)
                          select new { ur.UserId, Role = r.Name! }).ToListAsync(ct);
        return rows.GroupBy(x => x.UserId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Role).OrderBy(x => x).ToList());
    }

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
        var gateKey = $"admin:dashboard:{claimsPage}:{auditPage}:{pageSize}";
        if (_cache.TryGetValue(gateKey, out object? hit) && hit is not null)
            return Ok(hit);
        var gate = DashboardGates.GetOrAdd(gateKey, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            // Double-checked: another request may have filled the cache
            // while this one waited for the gate.
            if (_cache.TryGetValue(gateKey, out object? filled) && filled is not null)
                return Ok(filled);
            return await DashboardCoreAsync(claimsPage, auditPage, pageSize, ct);
        }
        finally { gate.Release(); }
    }

    private async Task<IActionResult> DashboardCoreAsync(int claimsPage, int auditPage, int pageSize, CancellationToken ct)
    {
        // Dashboard aggregates are read-heavy and change slowly; a short
        // cache makes repeat/back navigation instant instead of re-running
        // every aggregate query (the 12s dashboard load over the tunnel).
        var cacheKey = $"admin:dashboard:{claimsPage}:{auditPage}:{pageSize}";
        if (_cache.TryGetValue(cacheKey, out object? cachedDashboard) && cachedDashboard is not null)
            return Ok(cachedDashboard);
        var claims = _db.TniApplications.AsNoTracking();
        var since = DateTime.UtcNow.AddDays(-30);
        var trendStart = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(-5);
        // Status groups + monthly trend are aggregated in SQL; every
        // scalar count/sum is one round trip of subqueries. Previously
        // this endpoint ran ~20 sequential queries (including loading
        // every HR user and every claim of the last 6 months into memory
        // and Status.ToString() predicates that cannot seek an index).
        var statusCounts = await claims.GroupBy(x => x.Status)
            .Select(g => new { status = g.Key, count = g.Count() }).ToListAsync(ct);
        var byStatus = new[] { TniApplicationStatus.Draft, TniApplicationStatus.Submitted,
                TniApplicationStatus.DocumentReviewRequired, TniApplicationStatus.UnderReview,
                TniApplicationStatus.InformationRequested, TniApplicationStatus.Approved,
                TniApplicationStatus.Rejected }
            .Select(status => new { status = status.ToString(),
                count = statusCounts.FirstOrDefault(x => x.status == status)?.count ?? 0 }).ToList();
        var trendRows = await claims.Where(x => x.CreatedAt >= trendStart)
            .GroupBy(x => new { x.CreatedAt.Year, x.CreatedAt.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, claims = g.Count(),
                claimed = g.Sum(x => x.ActualAmountPaid),
                approved = g.Sum(x => x.HrApprovedAmount) ?? 0m }).ToListAsync(ct);
        var monthlyTrend = Enumerable.Range(0, 6).Select(offset =>
        {
            var month = trendStart.AddMonths(offset);
            var row = trendRows.FirstOrDefault(x => x.Year == month.Year && x.Month == month.Month);
            return new { month = month.ToString("MMM yyyy", CultureInfo.InvariantCulture),
                claims = row?.claims ?? 0, claimed = row?.claimed ?? 0m, approved = row?.approved ?? 0m };
        }).ToList();
        var counts = await _db.Users.AsNoTracking().Take(1).Select(_ => new
        {
            Users = _db.Users.Count(),
            HrReviewers = (from ur in _db.UserRoles
                           join r in _db.Roles on ur.RoleId equals r.Id
                           where r.Name == "HRReviewer" select ur).Count(),
            ClaimsTotal = _db.TniApplications.Count(),
            ClaimsLast30Days = _db.TniApplications.Count(x => x.CreatedAt >= since),
            TotalClaimed = _db.TniApplications.Sum(x => (decimal?)x.ActualAmountPaid) ?? 0m,
            TotalApproved = _db.TniApplications.Sum(x => x.HrApprovedAmount) ?? 0m,
            Documents = _db.TniApplicationDocuments.Count(x => x.IsCurrent),
            DocumentsTotal = _db.TniApplicationDocuments.Count(),
            DocumentsAwaitingReview = _db.TniApplicationDocuments.Count(
                x => x.VerificationStatus == DocumentVerificationStatus.RequiresReview && x.IsCurrent),
            MailSent = _db.TniReportEmailDeliveries.Count(x => x.Status == TniReportEmailDeliveryStatus.Sent),
            MailFailed = _db.TniReportEmailDeliveries.Count(x => x.Status == TniReportEmailDeliveryStatus.Failed),
            JobsPending = _db.TniApplicationProcessingJobs.Count(
                    x => x.Status == TniProcessingJobStatus.Pending || x.Status == TniProcessingJobStatus.Processing)
                + _db.TniReportDispatchJobs.Count(
                    x => x.Status == TniReportDispatchStatus.Pending || x.Status == TniReportDispatchStatus.Processing)
                + _db.TniFinalDecisionJobs.Count(x => x.Status == "Pending" || x.Status == "Processing"),
            FailedJobs = _db.TniApplicationProcessingJobs.Count(x => x.Status == TniProcessingJobStatus.Failed)
                + _db.TniReportDispatchJobs.Count(x => x.Status == TniReportDispatchStatus.Failed)
                + _db.TniFinalDecisionJobs.Count(x => x.Status == "Failed"),
            RecentAuditTotal = _db.TniAdminAuditLogs.Count()
        }).FirstOrDefaultAsync(ct);
        // Awaiting decision = HR queue statuses only; InformationRequested
        // waits on the employee, so counting it made dashboard/alert
        // counts disagree with the HR queue and notification items.
        var pendingClaims = byStatus.Where(x => x.status is "Submitted" or "UnderReview" or "DocumentReviewRequired").Sum(x => x.count);
        var payload = new
        {
            users = counts?.Users ?? 0,
            hrReviewers = counts?.HrReviewers ?? 0,
            claimsTotal = counts?.ClaimsTotal ?? 0,
            claimsLast30Days = counts?.ClaimsLast30Days ?? 0,
            byStatus,
            totalClaimed = counts?.TotalClaimed ?? 0m,
            totalApproved = counts?.TotalApproved ?? 0m,
            documents = counts?.Documents ?? 0,
            documentsTotal = counts?.DocumentsTotal ?? 0,
            documentsAwaitingReview = counts?.DocumentsAwaitingReview ?? 0,
            mailSent = counts?.MailSent ?? 0,
            mailFailed = counts?.MailFailed ?? 0,
            jobsPending = counts?.JobsPending ?? 0,
            pendingClaims,
            failedJobs = counts?.FailedJobs ?? 0,
            monthlyTrend,
            alerts = new[]
            {
                new { label = "Documents awaiting HR review", count = counts?.DocumentsAwaitingReview ?? 0, href = "/admin/documents?status=RequiresReview" },
                new { label = "Failed background jobs", count = counts?.FailedJobs ?? 0, href = "/admin/health" },
                new { label = "Failed report emails", count = counts?.MailFailed ?? 0, href = "/admin/notifications?status=Failed" },
                new { label = "Claims awaiting decision", count = pendingClaims, href = "/admin/claims" }
            },
            recentClaimsTotal = counts?.ClaimsTotal ?? 0,
            recentAuditTotal = counts?.RecentAuditTotal ?? 0,
            recentClaims = await claims.OrderByDescending(x => x.CreatedAt).Skip((claimsPage - 1) * pageSize).Take(pageSize)
                .Select(x => new { x.Id, x.ApplicationNumber, x.CertificationName, x.ExamCode, status = x.Status.ToString(), x.ActualAmountPaid, x.CreatedAt }).ToListAsync(ct),
            recentAudit = await _db.TniAdminAuditLogs.AsNoTracking().OrderByDescending(x => x.OccurredAtUtc).Skip((auditPage - 1) * pageSize).Take(pageSize)
                .Select(x => new { x.Action, x.Details, x.ActorEmail, x.OccurredAtUtc }).ToListAsync(ct)
        };
        _cache.Set(cacheKey, payload, TimeSpan.FromSeconds(15));
        return Ok(payload);
    }

    // ---------- Dashboard timeline / drill-down ----------
    // Range selector for the dashboard timeline (was fixed Last 6
    // months). Buckets are aggregated in SQL with a DateDiff bucket
    // index: exactly three grouped queries (claims, users added,
    // documents added) for any range, never a query per bucket.
    [HttpGet("dashboard/timeline")]
    public async Task<IActionResult> DashboardTimeline([FromQuery] string? range,
        [FromQuery] string? from, [FromQuery] string? to,
        [FromQuery] int tzOffsetMinutes = 0, CancellationToken ct = default)
    {
        // Buckets are the signed-in user's local calendar periods,
        // not UTC periods: a custom 29 Dec in IST previously ran
        // 29 Dec 00:00 UTC to 30 Dec 00:00 UTC (05:30 IST to next
        // 05:30 IST), so bucket labels/counts disagreed with the
        // local drill-down dates. Boundaries below are local naive
        // values; event timestamps are shifted by the same offset
        // in SQL and bucket start/end are converted back to UTC
        // for the drill-down.
        tzOffsetMinutes = Math.Clamp(tzOffsetMinutes, -720, 840);
        var now = DateTime.UtcNow.AddMinutes(tzOffsetMinutes);
        var today = now.Date;
        string granularity;
        string label;
        DateTime start, end;
        switch ((range ?? "6m").Trim().ToLowerInvariant())
        {
            case "day":
                granularity = "hour"; label = "Last day";
                end = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0).AddHours(1);
                start = end.AddHours(-24);
                break;
            case "7d":
                granularity = "day"; label = "Last 7 days";
                start = today.AddDays(-6); end = today.AddDays(1);
                break;
            case "month":
                granularity = "day"; label = "Last month";
                start = today.AddDays(-29); end = today.AddDays(1);
                break;
            case "custom":
            {
                if (from?.Length != 10 || to?.Length != 10
                    || !DateTime.TryParseExact(from, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var fromDate)
                    || !DateTime.TryParseExact(to, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var toDate))
                    return BadRequest(new ProblemDetails { Title = "Choose both From and To dates for a custom range.", Status = 400 });
                // Mirror the client validator exactly (invalid
                // years via a hand-edited URL must fail the same
                // way): years 2000..current user-local year, no
                // future dates, span at most five calendar years.
                if (fromDate.Year < 2000 || toDate.Year < 2000
                        || fromDate.Year > today.Year || toDate.Year > today.Year)
                    return BadRequest(new ProblemDetails { Title = $"Custom years must be between 2000 and {today.Year}.", Status = 400 });
                if (fromDate > toDate)
                    return BadRequest(new ProblemDetails { Title = "From date must be on or before To date.", Status = 400 });
                if (fromDate > today || toDate > today)
                    return BadRequest(new ProblemDetails { Title = "Custom dates cannot be in the future.", Status = 400 });
                if (toDate > fromDate.AddYears(5))
                    return BadRequest(new ProblemDetails { Title = "Custom range cannot exceed 5 years.", Status = 400 });
                start = fromDate.Date;
                end = toDate.Date.AddDays(1);
                var spanDays = (end - start).TotalDays;
                granularity = spanDays <= 2 ? "hour" : spanDays <= 62 ? "day" : "month";
                label = $"{start:dd MMM yyyy} – {toDate:dd MMM yyyy}";
                break;
            }
            case "6m":
            default:
                granularity = "month"; label = "Last 6 months";
                start = new DateTime(now.Year, now.Month, 1).AddMonths(-5);
                end = new DateTime(now.Year, now.Month, 1).AddMonths(1);
                break;
        }
        var cacheKey = $"admin:timeline:{range}:{from}:{to}:{tzOffsetMinutes}:{start:yyyyMMddHH}";
        if (_cache.TryGetValue(cacheKey, out object? cachedTimeline) && cachedTimeline is not null)
            return Ok(cachedTimeline);

        // Bucket boundaries: hourly/daily aligned to the range start;
        // monthly aligned to calendar months, clipped to the range.
        var buckets = new List<(DateTime Start, DateTime End, string Label)>();
        if (granularity == "month")
        {
            var firstMonth = new DateTime(start.Year, start.Month, 1);
            for (var i = 0; ; i++)
            {
                var bucketStart = i == 0 ? start : firstMonth.AddMonths(i);
                if (bucketStart >= end) break;
                var bucketEnd = firstMonth.AddMonths(i + 1);
                if (bucketEnd > end) bucketEnd = end;
                buckets.Add((bucketStart, bucketEnd,
                    firstMonth.AddMonths(i).ToString("MMM yyyy", CultureInfo.InvariantCulture)));
            }
        }
        else
        {
            var step = granularity == "hour" ? TimeSpan.FromHours(1) : TimeSpan.FromDays(1);
            for (var bucketStart = start; bucketStart < end; bucketStart += step)
            {
                var bucketLabel = granularity == "hour"
                    // Date + hour in the user's local time: HH:00 alone
                    // was ambiguous across midnight (two 12:00 buckets
                    // on different dates looked identical).
                    ? bucketStart.ToString("dd MMM HH:00", CultureInfo.InvariantCulture)
                    : (end - start).TotalDays <= 7
                        ? bucketStart.ToString("ddd dd MMM", CultureInfo.InvariantCulture)
                        : bucketStart.ToString("dd MMM", CultureInfo.InvariantCulture);
                buckets.Add((bucketStart, bucketStart + step, bucketLabel));
            }
        }

        async Task<List<(int Index, int Claims, decimal Claimed, decimal Approved)>> ClaimBucketsAsync()
        {
            var query = _db.TniApplications.AsNoTracking()
                .Where(x => x.CreatedAt.AddMinutes(tzOffsetMinutes) >= start && x.CreatedAt.AddMinutes(tzOffsetMinutes) < end);
            if (granularity == "hour")
                return (await query.GroupBy(x => EF.Functions.DateDiffHour(start, x.CreatedAt.AddMinutes(tzOffsetMinutes)))
                    .Select(g => new { Index = g.Key, Claims = g.Count(),
                        Claimed = g.Sum(x => x.ActualAmountPaid),
                        Approved = g.Sum(x => x.HrApprovedAmount) ?? 0m }).ToListAsync(ct))
                    .Select(x => (x.Index, x.Claims, x.Claimed, x.Approved)).ToList();
            if (granularity == "day")
                return (await query.GroupBy(x => EF.Functions.DateDiffDay(start, x.CreatedAt.AddMinutes(tzOffsetMinutes)))
                    .Select(g => new { Index = g.Key, Claims = g.Count(),
                        Claimed = g.Sum(x => x.ActualAmountPaid),
                        Approved = g.Sum(x => x.HrApprovedAmount) ?? 0m }).ToListAsync(ct))
                    .Select(x => (x.Index, x.Claims, x.Claimed, x.Approved)).ToList();
            return (await query.GroupBy(x => EF.Functions.DateDiffMonth(start, x.CreatedAt.AddMinutes(tzOffsetMinutes)))
                .Select(g => new { Index = g.Key, Claims = g.Count(),
                    Claimed = g.Sum(x => x.ActualAmountPaid),
                    Approved = g.Sum(x => x.HrApprovedAmount) ?? 0m }).ToListAsync(ct))
                .Select(x => (x.Index, x.Claims, x.Claimed, x.Approved)).ToList();
        }
        var claimRows = await ClaimBucketsAsync();
        var userRows = granularity switch
        {
            "hour" => await _db.Users.AsNoTracking().Where(x => x.CreatedAt.AddMinutes(tzOffsetMinutes) >= start && x.CreatedAt.AddMinutes(tzOffsetMinutes) < end)
                .GroupBy(x => EF.Functions.DateDiffHour(start, x.CreatedAt.AddMinutes(tzOffsetMinutes)))
                .Select(g => new { Index = g.Key, Count = g.Count() }).ToListAsync(ct),
            "day" => await _db.Users.AsNoTracking().Where(x => x.CreatedAt.AddMinutes(tzOffsetMinutes) >= start && x.CreatedAt.AddMinutes(tzOffsetMinutes) < end)
                .GroupBy(x => EF.Functions.DateDiffDay(start, x.CreatedAt.AddMinutes(tzOffsetMinutes)))
                .Select(g => new { Index = g.Key, Count = g.Count() }).ToListAsync(ct),
            _ => await _db.Users.AsNoTracking().Where(x => x.CreatedAt.AddMinutes(tzOffsetMinutes) >= start && x.CreatedAt.AddMinutes(tzOffsetMinutes) < end)
                .GroupBy(x => EF.Functions.DateDiffMonth(start, x.CreatedAt.AddMinutes(tzOffsetMinutes)))
                .Select(g => new { Index = g.Key, Count = g.Count() }).ToListAsync(ct),
        };
        var documentRows = granularity switch
        {
            "hour" => await _db.TniApplicationDocuments.AsNoTracking().Where(x => x.UploadedAt.AddMinutes(tzOffsetMinutes) >= start && x.UploadedAt.AddMinutes(tzOffsetMinutes) < end)
                .GroupBy(x => EF.Functions.DateDiffHour(start, x.UploadedAt.AddMinutes(tzOffsetMinutes)))
                .Select(g => new { Index = g.Key, Count = g.Count() }).ToListAsync(ct),
            "day" => await _db.TniApplicationDocuments.AsNoTracking().Where(x => x.UploadedAt.AddMinutes(tzOffsetMinutes) >= start && x.UploadedAt.AddMinutes(tzOffsetMinutes) < end)
                .GroupBy(x => EF.Functions.DateDiffDay(start, x.UploadedAt.AddMinutes(tzOffsetMinutes)))
                .Select(g => new { Index = g.Key, Count = g.Count() }).ToListAsync(ct),
            _ => await _db.TniApplicationDocuments.AsNoTracking().Where(x => x.UploadedAt.AddMinutes(tzOffsetMinutes) >= start && x.UploadedAt.AddMinutes(tzOffsetMinutes) < end)
                .GroupBy(x => EF.Functions.DateDiffMonth(start, x.UploadedAt.AddMinutes(tzOffsetMinutes)))
                .Select(g => new { Index = g.Key, Count = g.Count() }).ToListAsync(ct),
        };
        var claimsByIndex = claimRows.ToDictionary(x => x.Index);
        var usersByIndex = userRows.ToDictionary(x => x.Index, x => x.Count);
        var documentsByIndex = documentRows.ToDictionary(x => x.Index, x => x.Count);
        var payload = new
        {
            range = (range ?? "6m").Trim().ToLowerInvariant(),
            label,
            granularity,
            tzOffsetMinutes,
            buckets = buckets.Select((bucket, index) => new
            {
                label = bucket.Label,
                startUtc = DateTime.SpecifyKind(bucket.Start.AddMinutes(-tzOffsetMinutes), DateTimeKind.Utc),
                endUtc = DateTime.SpecifyKind(bucket.End.AddMinutes(-tzOffsetMinutes), DateTimeKind.Utc),
                claims = claimsByIndex.TryGetValue(index, out var claim) ? claim.Claims : 0,
                claimed = claimsByIndex.TryGetValue(index, out var claimedRow) ? claimedRow.Claimed : 0m,
                approved = claimsByIndex.TryGetValue(index, out var approvedRow) ? approvedRow.Approved : 0m,
                users = usersByIndex.GetValueOrDefault(index),
                documents = documentsByIndex.GetValueOrDefault(index)
            }).ToList()
        };
        _cache.Set(cacheKey, payload, TimeSpan.FromSeconds(15));
        return Ok(payload);
    }

    // Clicking a timeline period/bar: every claim, user added and
    // document added in that exact [fromUtc, toUtc) period, with
    // counts and independently paged lists. Counts are one round
    // trip of subqueries; each list is one joined query.
    [HttpGet("dashboard/timeline/drill")]
    public async Task<IActionResult> DashboardTimelineDrill([FromQuery] string? fromUtc,
        [FromQuery] string? toUtc, [FromQuery] int claimsPage = 1, [FromQuery] int usersPage = 1,
        [FromQuery] int documentsPage = 1, [FromQuery] int pageSize = 10, CancellationToken ct = default)
    {
        if (!DateTimeOffset.TryParse(fromUtc, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var fromParsed)
            || !DateTimeOffset.TryParse(toUtc, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var toParsed))
            return BadRequest(new ProblemDetails { Title = "Choose a timeline period first.", Status = 400 });
        var start = fromParsed.UtcDateTime;
        var end = toParsed.UtcDateTime;
        if (end <= start || (end - start).TotalDays > 400)
            return BadRequest(new ProblemDetails { Title = "Timeline period is invalid.", Status = 400 });
        claimsPage = Math.Max(1, claimsPage); usersPage = Math.Max(1, usersPage);
        documentsPage = Math.Max(1, documentsPage); pageSize = Math.Clamp(pageSize, 10, 50);
        var counts = await _db.Users.AsNoTracking().Take(1).Select(_ => new
        {
            Claims = _db.TniApplications.Count(x => x.CreatedAt >= start && x.CreatedAt < end),
            Users = _db.Users.Count(x => x.CreatedAt >= start && x.CreatedAt < end),
            Documents = _db.TniApplicationDocuments.Count(x => x.UploadedAt >= start && x.UploadedAt < end),
            Claimed = _db.TniApplications.Where(x => x.CreatedAt >= start && x.CreatedAt < end)
                .Sum(x => (decimal?)x.ActualAmountPaid) ?? 0m,
            Approved = _db.TniApplications.Where(x => x.CreatedAt >= start && x.CreatedAt < end)
                .Sum(x => x.HrApprovedAmount) ?? 0m
        }).FirstOrDefaultAsync(ct);
        // A stale page number (rows deleted / page size raised /
        // restored URL) returned an empty list under a non-zero
        // total. Clamp each list to its last real page.
        static int ClampPage(int page, int total, int size) =>
            Math.Clamp(page, 1, Math.Max(1, (int)Math.Ceiling(total / (double)size)));
        claimsPage = ClampPage(claimsPage, counts?.Claims ?? 0, pageSize);
        usersPage = ClampPage(usersPage, counts?.Users ?? 0, pageSize);
        documentsPage = ClampPage(documentsPage, counts?.Documents ?? 0, pageSize);
        var claims = await (from a in _db.TniApplications.AsNoTracking()
                            join u in _db.Users.AsNoTracking() on a.EmployeeUserId equals u.Id into owners
                            from u in owners.DefaultIfEmpty()
                            where a.CreatedAt >= start && a.CreatedAt < end
                            orderby a.CreatedAt descending
                            select new
                            {
                                a.Id, a.ApplicationNumber, a.CertificationName, a.ExamCode,
                                status = a.Status.ToString(), a.ActualAmountPaid, a.CreatedAt,
                                employeeName = u == null ? "" : u.FullName,
                                employeeEmail = u == null ? "" : u.Email,
                                employeeId = a.EmployeeId
                            })
            .Skip((claimsPage - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var users = await _db.Users.AsNoTracking()
            .Where(x => x.CreatedAt >= start && x.CreatedAt < end)
            .OrderByDescending(x => x.CreatedAt)
            .Skip((usersPage - 1) * pageSize).Take(pageSize)
            .Select(x => new { x.Id, x.FullName, x.Email, x.EmployeeId, x.CreatedAt,
                x.EmailConfirmed, x.IsCompanyEmailVerified }).ToListAsync(ct);
        var documents = await (from d in _db.TniApplicationDocuments.AsNoTracking()
                               join a in _db.TniApplications.AsNoTracking() on d.ApplicationId equals a.Id
                               where d.UploadedAt >= start && d.UploadedAt < end
                               orderby d.UploadedAt descending
                               select new
                               {
                                   d.Id, d.ApplicationId, a.ApplicationNumber, a.EmployeeId,
                                   a.CertificationName, type = d.DocumentType.ToString(),
                                   d.OriginalFileName, d.VersionNumber, d.IsCurrent,
                                   verification = d.VerificationStatus.ToString(), d.UploadedAt
                               })
            .Skip((documentsPage - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return Ok(new
        {
            startUtc = start, endUtc = end, pageSize,
            claimsTotal = counts?.Claims ?? 0, usersTotal = counts?.Users ?? 0,
            documentsTotal = counts?.Documents ?? 0,
            claimed = counts?.Claimed ?? 0m, approved = counts?.Approved ?? 0m,
            claimsPage, usersPage, documentsPage, claims, users, documents
        });
    }

    // ---------- Users / HR roles ----------
[HttpGet("users")]
    public async Task<IActionResult> Users([FromQuery] string? search, [FromQuery] string? role,
        [FromQuery] string? verified, [FromQuery] string? locked, [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25, CancellationToken ct = default)
    {
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 10, 100);
        var query = _users.Users.AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            // Token-by-token like claims search: "Singh Aditya" and
            // "Aditya 1103866" match across name/email/employee ID.
            foreach (var token in search.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(6))
            {
                var term = token;
                query = query.Where(u => u.Email!.Contains(term) || u.FullName.Contains(term) || u.EmployeeId.Contains(term));
            }
        }
        var verifiedValue = ParseBool(verified);
        if (verifiedValue is not null)
            // "Verification required" is NOT(both verified): a mixed
            // state (e.g. Admin EmailConfirmed only) must appear
            // under verified=false, not in neither filter.
            query = verifiedValue.Value
                ? query.Where(u => u.EmailConfirmed && u.IsCompanyEmailVerified)
                : query.Where(u => !(u.EmailConfirmed && u.IsCompanyEmailVerified));
        var lockedValue = ParseBool(locked);
        var now = DateTimeOffset.UtcNow;
        if (lockedValue == true) query = query.Where(u => u.LockoutEnd != null && u.LockoutEnd > now);
        if (lockedValue == false) query = query.Where(u => u.LockoutEnd == null || u.LockoutEnd <= now);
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
        var list = await query.AsNoTracking().OrderBy(u => u.FullName).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(u => new { u.Id, u.FullName, u.Email, u.EmployeeId, u.EmailConfirmed,
                u.IsCompanyEmailVerified, u.LockoutEnd }).ToListAsync(ct);
        var rolesByUser = await RolesForUsersAsync(list.Select(u => u.Id).ToList(), ct);
        var rows = list.Select(u => new
        {
            u.Id, u.FullName, u.Email, u.EmployeeId, u.EmailConfirmed, u.IsCompanyEmailVerified,
            u.LockoutEnd,
            roles = rolesByUser.GetValueOrDefault(u.Id) ?? [],
            isAdmin = TniAdminPolicy.IsAdminEmail(u.Email)
        }).ToList();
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
        var has = (await RolesForUsersAsync([user.Id], ct))
            .GetValueOrDefault(user.Id)?.Contains("HRReviewer") == true;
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
        [FromQuery] string? from, [FromQuery] string? to, [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25, CancellationToken ct = default)
    {
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 10, 100);
        var query = from a in _db.TniApplications.AsNoTracking()
                    join u in _db.Users.AsNoTracking() on a.EmployeeUserId equals u.Id into owners
                    from u in owners.DefaultIfEmpty()
                    select new { a, u };
        if (!string.IsNullOrWhiteSpace(search))
        {
            // Multi-word terms match token-by-token across fields, so
            // "azure under review", an employee name + exam code, a
            // provider, status or partial Application ID all find the
            // claim instead of requiring one exact phrase in one field.
            foreach (var token in search.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(6))
            {
                var term = token;
                // Compact form so AB101 finds exam code AB-101 (and a
                // hyphenless Application ID / approval reference).
                var compact = term.Replace("-", "").Replace("_", "");
                var isId = Guid.TryParse(term, out var claimId);
                // Match the visible status label too: "Closed" must
                // find Approved — Closed / Rejected — Closed, whose
                // enum names never contain that word (Closed search
                // returned 0 against on-screen closed claims).
                var statuses = Enum.GetValues<TniApplicationStatus>()
                    .Where(st => st.MatchesSearchToken(term))
                    .ToArray();
                query = query.Where(x => (isId && x.a.Id == claimId)
                    || statuses.Contains(x.a.Status)
                    || x.a.ApplicationNumber.Contains(term) || x.a.ApprovalReference.Contains(term)
                    || x.a.ApplicationNumber.Replace("-", "").Contains(compact)
                    || x.a.ApprovalReference.Replace("-", "").Contains(compact)
                    || x.a.CertificationName.Contains(term) || x.a.Provider.Contains(term)
                    || x.a.Category.Contains(term) || x.a.Result.Contains(term)
                    || x.a.ExamCode.Contains(term) || x.a.ExamCode.Replace("-", "").Contains(compact)
                    || x.a.EmployeeId.Contains(term)
                    || (x.u != null && ((x.u.Email != null && x.u.Email.Contains(term))
                        || x.u.FullName.Contains(term) || x.u.EmployeeId.Contains(term))));
            }
        }
        if (ParseEnum<TniApplicationStatus>(status) is { } claimStatus)
            query = query.Where(x => x.a.Status == claimStatus);
        if (ParseDate(from) is { } fromDate) query = query.Where(x => x.a.CreatedAt >= fromDate.Date);
        if (ParseDate(to) is { } toDate) query = query.Where(x => x.a.CreatedAt < toDate.Date.AddDays(1));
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
        [FromQuery] string? status, [FromQuery] string? current, [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25, CancellationToken ct = default)
    {
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 10, 100);
        var query = from d in _db.TniApplicationDocuments.AsNoTracking()
                    join a in _db.TniApplications.AsNoTracking() on d.ApplicationId equals a.Id
                    join u in _db.Users.AsNoTracking() on a.EmployeeUserId equals u.Id into owners
                    from u in owners.DefaultIfEmpty()
                    select new { d, a, u };
        if (!string.IsNullOrWhiteSpace(search))
        {
            // Token-by-token like Claims, including the visible claim
            // status label: Documents "Closed" returned 0 because
            // this endpoint never matched application status at all,
            // while its rows belong to Approved — Closed /
            // Rejected — Closed claims. Document type/verification
            // labels are searchable for the same reason.
            foreach (var token in search.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(6))
            {
                var term = token;
                var compact = term.Replace("-", "").Replace("_", "");
                var isId = Guid.TryParse(term, out var claimId);
                var statuses = Enum.GetValues<TniApplicationStatus>()
                    .Where(st => st.MatchesSearchToken(term))
                    .ToArray();
                var documentTypes = Enum.GetValues<TniDocumentType>()
                    .Where(type => type.ToString().Contains(compact, StringComparison.OrdinalIgnoreCase))
                    .ToArray();
                var verificationStatuses = Enum.GetValues<DocumentVerificationStatus>()
                    .Where(status => status.ToString().Contains(compact, StringComparison.OrdinalIgnoreCase))
                    .ToArray();
                query = query.Where(x => (isId && x.a.Id == claimId)
                    || statuses.Contains(x.a.Status)
                    || documentTypes.Contains(x.d.DocumentType)
                    || verificationStatuses.Contains(x.d.VerificationStatus)
                    || x.d.OriginalFileName.Contains(term)
                    || x.a.ApplicationNumber.Contains(term)
                    || x.a.ApplicationNumber.Replace("-", "").Contains(compact)
                    || x.a.ApprovalReference.Contains(term)
                    || x.a.ApprovalReference.Replace("-", "").Contains(compact)
                    || x.a.EmployeeId.Contains(term) || x.a.CertificationName.Contains(term)
                    || x.a.Provider.Contains(term) || x.a.Category.Contains(term)
                    || x.a.Result.Contains(term) || x.a.ExamCode.Contains(term)
                    || x.a.ExamCode.Replace("-", "").Contains(compact)
                    || (x.u != null && ((x.u.Email != null && x.u.Email.Contains(term))
                        || x.u.FullName.Contains(term) || x.u.EmployeeId.Contains(term))));
            }
        }
        if (ParseEnum<TniDocumentType>(type) is { } documentType)
            query = query.Where(x => x.d.DocumentType == documentType);
        if (ParseEnum<DocumentVerificationStatus>(status) is { } verificationStatus)
            query = query.Where(x => x.d.VerificationStatus == verificationStatus);
        if (ParseBool(current) is { } currentValue) query = query.Where(x => x.d.IsCurrent == currentValue);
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
        if (application.Status is TniApplicationStatus.Approved or TniApplicationStatus.Rejected or TniApplicationStatus.Draft)
            return Conflict(new ProblemDetails { Title = "Closed or draft claims cannot be requeued.", Status = 409 });
        if (await _db.TniApplicationProcessingJobs.AnyAsync(x => x.ApplicationId == id && (x.Status == TniProcessingJobStatus.Pending || x.Status == TniProcessingJobStatus.Processing), ct))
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
        if (ParseEnum<TniReportEmailDeliveryStatus>(status) is { } deliveryStatus)
            deliveries = deliveries.Where(x => x.Status == deliveryStatus);
        if (ParseEnum<TniReportDispatchStatus>(status) is { } dispatchStatus)
            dispatch = dispatch.Where(x => x.Status == dispatchStatus);
        if (!string.IsNullOrWhiteSpace(status))
            final = final.Where(x => x.Status == status);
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
            totalDeliveries = await deliveries.CountAsync(ct),
            totalDispatchJobs = await dispatch.CountAsync(ct),
            totalFinalDecisionJobs = await final.CountAsync(ct), page, pageSize
        });
    }

    [HttpPost("mail/dispatch/{id:guid}/retry")]
    public async Task<IActionResult> RetryDispatch(Guid id, CancellationToken ct)
    {
        var job = await _db.TniReportDispatchJobs.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (job is null) return NotFound();
        if (job.Status == TniReportDispatchStatus.Completed) return Conflict(new ProblemDetails { Title = "Completed mail jobs cannot be retried.", Status = 409 });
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


    // ---------- Approval signature (sponsorship + claim approval only) ----------
    // Deliberately separate from branding: this image is never public and
    // is consumed only by the sponsorship-letter and claim-approval PDF
    // generators through IApprovalSignatureProvider.
    [HttpGet("approval-signature")]
    public async Task<IActionResult> ApprovalSignature(CancellationToken ct)
    {
        var row = await _db.TniApprovalSignatures.AsNoTracking()
            .Where(x => x.Id == 1)
            .Select(x => new { x.FileName, x.ContentType, x.Sha256, x.UploadedByEmail, x.UploadedAtUtc, Size = x.ImageBytes.Length })
            .SingleOrDefaultAsync(ct);
        return Ok(new { configured = row is not null, signature = row });
    }

    [HttpGet("approval-signature/image")]
    public async Task<IActionResult> ApprovalSignatureImage(CancellationToken ct)
    {
        var row = await _db.TniApprovalSignatures.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == 1, ct);
        if (row is null) return NotFound();
        Response.Headers.CacheControl = "no-store";
        return File(row.ImageBytes, row.ContentType, row.FileName);
    }

    [HttpPost("approval-signature")]
    [RequestSizeLimit(2 * 1024 * 1024)]
    public async Task<IActionResult> UploadApprovalSignature(IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
            return BadRequest(new ProblemDetails { Title = "Choose a signature image to upload.", Status = 400 });
        if (file.Length > 1024 * 1024)
            return BadRequest(new ProblemDetails { Title = "Signature image must be 1 MB or smaller.", Status = 400 });
        await using var stream = file.OpenReadStream();
        using var memory = new MemoryStream();
        await stream.CopyToAsync(memory, ct);
        var bytes = memory.ToArray();
        var contentType = DetectSignatureImage(bytes);
        if (contentType is null)
            return BadRequest(new ProblemDetails { Title = "Signature must be a valid PNG, JPEG or WebP image.", Status = 400 });
        var fileName = Path.GetFileName(file.FileName);
        if (string.IsNullOrWhiteSpace(fileName)) fileName = "approval-signature";
        if (fileName.Length > 260) fileName = fileName[^260..];
        var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        var existing = await _db.TniApprovalSignatures.SingleOrDefaultAsync(x => x.Id == 1, ct);
        if (existing is null)
            _db.TniApprovalSignatures.Add(TniApprovalSignature.Create(bytes, contentType, fileName, hash, Actor));
        else
            existing.Update(bytes, contentType, fileName, hash, Actor);
        AddAudit("UploadApprovalSignature", $"{fileName} ({contentType}, {bytes.Length} bytes, sha256 {hash[..12]}…)");
        await _db.SaveChangesAsync(ct);
        return Ok(new { configured = true, fileName, contentType, size = bytes.Length, sha256 = hash });
    }

    [HttpDelete("approval-signature")]
    public async Task<IActionResult> DeleteApprovalSignature(CancellationToken ct)
    {
        var existing = await _db.TniApprovalSignatures.SingleOrDefaultAsync(x => x.Id == 1, ct);
        if (existing is null) return Ok(new { configured = false });
        _db.TniApprovalSignatures.Remove(existing);
        AddAudit("DeleteApprovalSignature", existing.FileName);
        await _db.SaveChangesAsync(ct);
        return Ok(new { configured = false });
    }

    private static string? DetectSignatureImage(byte[] bytes)
    {
        if (bytes.Length >= 8 && bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
            return "image/png";
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            return "image/jpeg";
        if (bytes.Length >= 12 &&
            System.Text.Encoding.ASCII.GetString(bytes, 0, 4) == "RIFF" &&
            System.Text.Encoding.ASCII.GetString(bytes, 8, 4) == "WEBP")
            return "image/webp";
        return null;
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
        // One query for all existing rows (was one query per setting).
        var keys = request.Settings.Select(x => x.Key).Distinct().ToList();
        var existingByKey = await _db.TniAdminSettings
            .Where(x => keys.Contains(x.Key)).ToDictionaryAsync(x => x.Key, ct);
        foreach (var setting in request.Settings)
        {
            if (existingByKey.TryGetValue(setting.Key, out var existing))
                existing.Update(setting.Value ?? "", Actor);
            else
            {
                var created = TniAdminSetting.Create(setting.Key, setting.Value ?? "", Actor);
                _db.TniAdminSettings.Add(created);
                existingByKey[setting.Key] = created;
            }
        }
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
            actions = await _cache.GetOrCreateAsync("admin:audit-actions", async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5);
                return (await _db.TniAdminAuditLogs.AsNoTracking().Select(x => x.Action).Distinct().ToListAsync(ct))
                    .Union(["GrantHrReviewer", "RevokeHrReviewer", "LockUser", "UnlockUser",
                        "AdministratorBootstrap", "UpdateSetting", "UpdateSettings", "ResetSettings",
                        "TriggerPasswordReset", "UploadApprovalSignature", "DeleteApprovalSignature",
                        "RequeueClaimProcessing", "RetryReportDispatch", "RetryFinalDecisionMail",
                        "ExportClaimsCsv", "ExportUsersCsv", "ExportDocumentsCsv", "ExportAuditCsv"])
                    .OrderBy(x => x).ToList();
            }),
            workflowTotal = await _db.TniApplicationWorkflowEvents.CountAsync(ct),
            workflowEvents = await (from e in _db.TniApplicationWorkflowEvents.AsNoTracking()
                join a in _db.TniApplications.AsNoTracking() on e.ApplicationId equals a.Id into apps
                from a in apps.DefaultIfEmpty()
                orderby e.OccurredAtUtc descending
                select new { e.ApplicationId, applicationNumber = a == null ? "" : a.ApplicationNumber,
                    e.EventType, e.FromStatus, e.ToStatus, e.ActorRole, e.OccurredAtUtc })
                .Skip((workflowPage - 1) * pageSize).Take(pageSize).ToListAsync(ct),
            total,
            adminAuditTotal = string.IsNullOrWhiteSpace(search) && string.IsNullOrWhiteSpace(action)
                ? total : await _db.TniAdminAuditLogs.CountAsync(ct),
            page, pageSize,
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
        // CanConnect + pending-migration scan on every Health load was
        // the slow part; cache the database/migration state for a minute.
        var dbState = await _cache.GetOrCreateAsync("admin:health-db", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1);
            var connected = await _db.Database.CanConnectAsync(ct);
            var pendingMigrations = connected
                ? (await _db.Database.GetPendingMigrationsAsync(ct)).ToArray() : [];
            return (Connected: connected, Pending: pendingMigrations);
        });
        var canConnect = dbState.Connected;
        var pending = dbState.Pending;
        var processing = _db.TniApplicationProcessingJobs.AsNoTracking().AsQueryable();
        var dispatch = _db.TniReportDispatchJobs.AsNoTracking().AsQueryable();
        var final = _db.TniFinalDecisionJobs.AsNoTracking().AsQueryable();
        if (ParseEnum<TniProcessingJobStatus>(status) is { } processingStatus)
            processing = processing.Where(x => x.Status == processingStatus);
        if (ParseEnum<TniReportDispatchStatus>(status) is { } dispatchStatus)
            dispatch = dispatch.Where(x => x.Status == dispatchStatus);
        if (!string.IsNullOrWhiteSpace(status))
            final = final.Where(x => x.Status == status);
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
        [FromQuery] string? from, [FromQuery] string? to, [FromQuery] string? role,
        [FromQuery] string? documentStatus = null, [FromQuery] string? action = null,
        CancellationToken ct = default)
    {
        var claimQuery = _db.TniApplications.AsNoTracking().AsQueryable();
        if (ParseEnum<TniApplicationStatus>(status) is { } claimStatus)
            claimQuery = claimQuery.Where(x => x.Status == claimStatus);
        if (ParseDate(from) is { } fromDate) claimQuery = claimQuery.Where(x => x.CreatedAt >= fromDate.Date);
        if (ParseDate(to) is { } toDate) claimQuery = claimQuery.Where(x => x.CreatedAt < toDate.Date.AddDays(1));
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
        if (ParseEnum<DocumentVerificationStatus>(documentStatus) is { } docStatus)
            documentQuery = documentQuery.Where(x => x.VerificationStatus == docStatus);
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
        [FromQuery] string? from, [FromQuery] string? to, CancellationToken ct = default)
    {
        var claimQuery = _db.TniApplications.AsNoTracking().AsQueryable();
        if (ParseEnum<TniApplicationStatus>(status) is { } claimStatus)
            claimQuery = claimQuery.Where(x => x.Status == claimStatus);
        if (ParseDate(from) is { } fromDate) claimQuery = claimQuery.Where(x => x.CreatedAt >= fromDate.Date);
        if (ParseDate(to) is { } toDate) claimQuery = claimQuery.Where(x => x.CreatedAt < toDate.Date.AddDays(1));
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
        [FromQuery] string? verified, CancellationToken ct = default)
    {
        var userQuery = _users.Users.AsQueryable();
        if (ParseBool(verified) is { } verifiedValue)
            userQuery = verifiedValue
                ? userQuery.Where(u => u.EmailConfirmed && u.IsCompanyEmailVerified)
                : userQuery.Where(u => !(u.EmailConfirmed && u.IsCompanyEmailVerified));
        if (!string.IsNullOrWhiteSpace(role))
        {
            // Role filter in SQL before Take (was: take 5,000, then a
            // GetRolesAsync query per user, twice per exported row).
            var roleName = role.Trim();
            userQuery = from u in userQuery
                        join ur in _db.UserRoles on u.Id equals ur.UserId
                        join r in _db.Roles on ur.RoleId equals r.Id
                        where r.Name == roleName
                        select u;
        }
        var list = await userQuery.AsNoTracking().OrderBy(u => u.FullName).Take(5000)
            .Select(u => new { u.Id, u.FullName, u.Email, u.EmployeeId, u.EmailConfirmed }).ToListAsync(ct);
        var rolesByUser = await RolesForUsersAsync(list.Select(u => u.Id).ToList(), ct);
        var sb = new StringBuilder("FullName,Email,EmployeeId,EmailConfirmed,Roles\n");
        foreach (var u in list)
            sb.AppendLine(string.Join(",", Csv(u.FullName), Csv(u.Email), Csv(u.EmployeeId), u.EmailConfirmed,
                Csv(string.Join(";", rolesByUser.GetValueOrDefault(u.Id) ?? []))));
        await AuditAsync("ExportUsersCsv", $"{list.Count} rows", ct);
        return File(Encoding.UTF8.GetBytes(sb.ToString()), "text/csv", "tni-users.csv");
    }

    [HttpGet("exports/documents.csv")]
    public async Task<IActionResult> ExportDocuments([FromQuery] string? status, CancellationToken ct = default)
    {
        var query = from d in _db.TniApplicationDocuments.AsNoTracking()
                    join a in _db.TniApplications.AsNoTracking() on d.ApplicationId equals a.Id
                    select new { d, a };
        if (ParseEnum<DocumentVerificationStatus>(status) is { } docStatus)
            query = query.Where(x => x.d.VerificationStatus == docStatus);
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
