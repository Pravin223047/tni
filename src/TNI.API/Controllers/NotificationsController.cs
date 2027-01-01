using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using TNI.Domain.Entities;
using TNI.Domain.Enums;
using TNI.Domain.Policies;
using TNI.Infrastructure.Persistence.Context;

namespace TNI.API.Controllers;

/// <summary>
/// Enterprise notification centre for Employee, HR and Admin.
/// Notifications are derived from live data (own claim workflow events,
/// HR review queue, Admin alerts) so they never go stale; per-user
/// read/dismissed state is persisted in TniNotificationStates.
/// A caller can only see or act on notifications derived for their own
/// account/role — the exact Admin additionally receives Admin alerts
/// and HR queue items. Marking read/dismiss/detail validate the key
/// against the caller's current derived set.
/// </summary>
[ApiController]
[Authorize]
[Route("api/notifications")]
public sealed class NotificationsController(TNIIntelligenceDbContext db, IMemoryCache cache) : ControllerBase
{
    public sealed record NotificationItem(
        string Key, string Category, string Title, string Detail, string Href,
        string Severity, DateTime OccurredAtUtc, bool IsRead);
    public sealed record NotificationList(
        int UnreadCount, int TotalCount, IReadOnlyList<NotificationItem> Items);
    public sealed record SetReadRequest(bool Read);

    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] string? filter = "all", [FromQuery] int take = 50, CancellationToken ct = default)
    {
        if (!TryGetUserId(out var userId)) return Unauthorized();
        var items = await DeriveAsync(userId, ct);
        var visible = items.Where(x => !x.Dismissed).ToList();
        var unread = visible.Count(x => !x.Item.IsRead);
        var selected = string.Equals(filter, "unread", StringComparison.OrdinalIgnoreCase)
            ? visible.Where(x => !x.Item.IsRead)
            : visible;
        return Ok(new NotificationList(unread, visible.Count,
            selected.Take(Math.Clamp(take, 1, 100)).Select(x => x.Item).ToList()));
    }

    [HttpGet("{key}")]
    public async Task<IActionResult> Detail(string key, CancellationToken ct = default)
    {
        if (!TryGetUserId(out var userId)) return Unauthorized();
        var match = (await DeriveAsync(userId, ct))
            .FirstOrDefault(x => !x.Dismissed && x.Item.Key == key);
        return match is null ? NotFound() : Ok(match.Item);
    }

    [HttpPost("{key}/read")]
    public async Task<IActionResult> SetRead(string key, [FromBody] SetReadRequest request, CancellationToken ct = default)
    {
        if (!TryGetUserId(out var userId)) return Unauthorized();
        if (!await IsDerivedForCallerAsync(userId, key, ct)) return NotFound();
        var state = await GetOrCreateStateAsync(userId, key, ct);
        state.SetRead(request.Read);
        await db.SaveChangesAsync(ct);
        cache.Remove(CacheKey(userId));
        return Ok(new { key, isRead = state.IsRead });
    }

    [HttpPost("{key}/dismiss")]
    public async Task<IActionResult> Dismiss(string key, CancellationToken ct = default)
    {
        if (!TryGetUserId(out var userId)) return Unauthorized();
        if (!await IsDerivedForCallerAsync(userId, key, ct)) return NotFound();
        var state = await GetOrCreateStateAsync(userId, key, ct);
        state.Dismiss();
        await db.SaveChangesAsync(ct);
        cache.Remove(CacheKey(userId));
        return Ok(new { key, dismissed = true });
    }

    [HttpPost("read-all")]
    public async Task<IActionResult> ReadAll(CancellationToken ct = default)
    {
        if (!TryGetUserId(out var userId)) return Unauthorized();
        var keys = (await DeriveAsync(userId, ct)).Where(x => !x.Dismissed).Select(x => x.Item.Key).ToList();
        foreach (var state in await GetOrCreateStatesAsync(userId, keys, ct))
            state.SetRead(true);
        await db.SaveChangesAsync(ct);
        cache.Remove(CacheKey(userId));
        return Ok(new { updated = keys.Count, unreadCount = 0 });
    }

    [HttpPost("clear")]
    public async Task<IActionResult> Clear(CancellationToken ct = default)
    {
        if (!TryGetUserId(out var userId)) return Unauthorized();
        var keys = (await DeriveAsync(userId, ct)).Where(x => !x.Dismissed).Select(x => x.Item.Key).ToList();
        foreach (var state in await GetOrCreateStatesAsync(userId, keys, ct))
            state.Dismiss();
        await db.SaveChangesAsync(ct);
        cache.Remove(CacheKey(userId));
        return Ok(new { cleared = keys.Count, unreadCount = 0, totalCount = 0 });
    }

    private bool TryGetUserId(out Guid userId) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId);

    private async Task<bool> IsDerivedForCallerAsync(Guid userId, string key, CancellationToken ct) =>
        (await DeriveAsync(userId, ct)).Any(x => x.Item.Key == key);

    private async Task<TniNotificationState> GetOrCreateStateAsync(Guid userId, string key, CancellationToken ct)
    {
        var state = await db.TniNotificationStates
            .FirstOrDefaultAsync(x => x.UserId == userId && x.NotificationKey == key, ct);
        if (state is not null) return state;
        state = TniNotificationState.Create(userId, key);
        db.TniNotificationStates.Add(state);
        return state;
    }

    // One query for all existing states instead of one per key.
    private async Task<List<TniNotificationState>> GetOrCreateStatesAsync(
        Guid userId, List<string> keys, CancellationToken ct)
    {
        var existing = await db.TniNotificationStates
            .Where(x => x.UserId == userId && keys.Contains(x.NotificationKey))
            .ToDictionaryAsync(x => x.NotificationKey, ct);
        var states = new List<TniNotificationState>(keys.Count);
        foreach (var key in keys)
        {
            if (!existing.TryGetValue(key, out var state))
            {
                state = TniNotificationState.Create(userId, key);
                db.TniNotificationStates.Add(state);
            }
            states.Add(state);
        }
        return states;
    }

    private sealed record Derived(NotificationItem Item, bool Dismissed);
    private sealed record RawNotification(
        string Key, string Category, string Title, string Detail, string Href,
        string Severity, DateTime At);

    // Derived notifications change only when claims/jobs change; a short
    // per-user cache makes bell/panel/poll loads instant instead of
    // re-running every derivation query on each open. Only the raw
    // derived set is cached: read/dismiss state is applied fresh on
    // every request. Caching the state-applied list let an in-flight
    // derivation that started before Mark read/dismiss re-cache the
    // old unread state after the mutation invalidated the entry, so
    // the badge auto-changed back on the next poll/open.
    private string CacheKey(Guid userId) =>
        $"notifications:{userId:D}:{TniAdminPolicy.IsExactAdmin(User)}:{TniAdminPolicy.HasHrAccess(User)}";

    private async Task<List<Derived>> DeriveAsync(Guid userId, CancellationToken ct)
    {
        if (!cache.TryGetValue(CacheKey(userId), out List<RawNotification>? raw) || raw is null)
        {
            raw = await DeriveCoreAsync(userId, ct);
            cache.Set(CacheKey(userId), raw, TimeSpan.FromSeconds(10));
        }
        var keys = raw.Select(x => x.Key).ToList();
        var states = await db.TniNotificationStates.AsNoTracking()
            .Where(x => x.UserId == userId && keys.Contains(x.NotificationKey))
            .ToDictionaryAsync(x => x.NotificationKey, ct);
        return raw.Select(x =>
            {
                states.TryGetValue(x.Key, out var state);
                return new Derived(
                    new NotificationItem(x.Key, x.Category, x.Title, x.Detail, x.Href,
                        x.Severity, x.At, state?.IsRead ?? false),
                    state?.IsDismissed ?? false);
            })
            .ToList();
    }

    private async Task<List<RawNotification>> DeriveCoreAsync(Guid userId, CancellationToken ct)
    {
        var raw = new List<RawNotification>();
        var isExactAdmin = TniAdminPolicy.IsExactAdmin(User);
        var hasHrAccess = TniAdminPolicy.HasHrAccess(User);

        // Employee: workflow events on own claims (not own actions).
        // System events have a NULL actor: a plain != excluded them in
        // SQL, leaving employee notifications permanently empty.
        // Resolve own applications first (EmployeeUserId index), then read
        // events by ApplicationId (composite index) instead of joining and
        // sorting the whole workflow-event table on every bell load.
        var ownApps = await db.TniApplications.AsNoTracking()
            .Where(a => a.EmployeeUserId == userId)
            .Select(a => new { a.Id, a.ApplicationNumber, a.CertificationName, a.ExamCode })
            .ToListAsync(ct);
        var ownAppIds = ownApps.Select(a => a.Id).ToList();
        var ownAppById = ownApps.ToDictionary(a => a.Id);
        var ownEventRows = ownAppIds.Count == 0
            ? []
            : await db.TniApplicationWorkflowEvents.AsNoTracking()
                .Where(e => ownAppIds.Contains(e.ApplicationId) && (e.ActorUserId == null || e.ActorUserId != userId))
                .OrderByDescending(e => e.OccurredAtUtc)
                .Take(50)
                .Select(e => new
                {
                    e.Id, e.EventType, e.ToStatus, e.Remarks, e.OccurredAtUtc, e.ApplicationId
                })
                .ToListAsync(ct);
        var ownEvents = ownEventRows.Select(e => new
        {
            e.Id, e.EventType, e.ToStatus, e.Remarks, e.OccurredAtUtc, e.ApplicationId,
            ownAppById[e.ApplicationId].ApplicationNumber,
            ownAppById[e.ApplicationId].CertificationName,
            ownAppById[e.ApplicationId].ExamCode
        }).ToList();
        foreach (var e in ownEvents)
        {
            raw.Add(new RawNotification(
                $"wf:{e.Id:D}", "Employee",
                $"{Humanize(e.EventType)} — {e.CertificationName}",
                $"{e.ApplicationNumber} · {e.ExamCode} · Status: {Humanize(e.ToStatus)}" +
                    (string.IsNullOrWhiteSpace(e.Remarks) ? "" : $" · {e.Remarks.Trim()}"),
                $"/applications/{e.ApplicationId:D}",
                e.ToStatus is "Rejected" or "InformationRequested" ? "warning" : "info",
                e.OccurredAtUtc));
        }

        // HR (and exact Admin): claims awaiting review/decision.
        if (hasHrAccess)
        {
            var queue = await db.TniApplications.AsNoTracking()
                .Where(a => a.EmployeeUserId != userId
                    && (a.Status == TniApplicationStatus.Submitted
                        || a.Status == TniApplicationStatus.UnderReview
                        || a.Status == TniApplicationStatus.DocumentReviewRequired))
                .OrderByDescending(a => a.UpdatedAt)
                .Take(20)
                .Select(a => new { a.Id, a.ApplicationNumber, a.CertificationName, a.ExamCode, a.Status, a.UpdatedAt })
                .ToListAsync(ct);
            foreach (var a in queue)
            {
                raw.Add(new RawNotification(
                    $"hr:claim:{a.Id:D}:{a.Status}", "HR",
                    $"Claim awaiting HR review — {a.CertificationName}",
                    $"{a.ApplicationNumber} · {a.ExamCode} · Status: {Humanize(a.Status.ToString())}",
                    $"/hr/claims/{a.Id:D}", "info", a.UpdatedAt));
            }
        }

        var ownTrainingEvents = await (from e in db.TrainingApplicationEvents.AsNoTracking()
            join a in db.TrainingApplications.AsNoTracking() on e.TrainingApplicationId equals a.Id
            where a.EmployeeUserId == userId && (e.ActorUserId == null || e.ActorUserId != userId)
            orderby e.OccurredAtUtc descending
            select new { EventId = e.Id, e.EventType, e.ToStatus, e.Remarks, e.OccurredAtUtc, a.Id, a.ApplicationNumber, a.CertificationName })
            .Take(50).ToListAsync(ct);
        foreach (var e in ownTrainingEvents)
            raw.Add(new RawNotification($"training:{e.EventId:D}", "Employee",
                $"Training {Humanize(e.ToStatus)} — {e.CertificationName}",
                $"{e.ApplicationNumber} · Status: {Humanize(e.ToStatus)}" + (string.IsNullOrWhiteSpace(e.Remarks) ? "" : $" · {e.Remarks.Trim()}"),
                $"/training-applications/{e.Id:D}", e.ToStatus is "Rejected" or "RequiresInfo" ? "warning" : "info", e.OccurredAtUtc));
        if (hasHrAccess)
        {
            var trainingQueue = await db.TrainingApplications.AsNoTracking()
                .Where(a => a.EmployeeUserId != userId && a.Status == TrainingApplicationStatus.InReview)
                .OrderByDescending(a => a.UpdatedAt).Take(20)
                .Select(a => new { a.Id, a.ApplicationNumber, a.CertificationName, a.TotalEstimatedCost, a.UpdatedAt }).ToListAsync(ct);
            foreach (var a in trainingQueue)
                raw.Add(new RawNotification($"hr:training:{a.Id:D}", "HR",
                    $"Training awaiting HR decision — {a.CertificationName}",
                    $"{a.ApplicationNumber} · ₹{a.TotalEstimatedCost:N2}", $"/training-applications/{a.Id:D}", "info", a.UpdatedAt));
        }

        // Exact Admin only: operational alerts. The count is part of
        // the key, so a changed count surfaces as a fresh notification
        // even after the previous one was read or dismissed.
        if (isExactAdmin)
        {
            var now = DateTime.UtcNow;
            // One SQL round trip for all Admin counts, with typed enum
            // predicates so the Status indexes are used. The previous
            // stringified-status predicates could not seek an index and
            // each count was its own sequential query.
            var counts = await db.Users.AsNoTracking().Take(1).Select(_ => new
            {
                DocsAwaiting = db.TniApplicationDocuments.Count(
                    x => x.VerificationStatus == DocumentVerificationStatus.RequiresReview && x.IsCurrent),
                FailedJobs = db.TniApplicationProcessingJobs.Count(x => x.Status == TniProcessingJobStatus.Failed)
                    + db.TniReportDispatchJobs.Count(x => x.Status == TniReportDispatchStatus.Failed)
                    + db.TniFinalDecisionJobs.Count(x => x.Status == "Failed"),
                FailedMail = db.TniReportEmailDeliveries.Count(
                    x => x.Status == TniReportEmailDeliveryStatus.Failed),
                PendingClaims = db.TniApplications.Count(
                    a => a.Status == TniApplicationStatus.Submitted
                        || a.Status == TniApplicationStatus.UnderReview
                        || a.Status == TniApplicationStatus.DocumentReviewRequired)
            }).FirstOrDefaultAsync(ct);
            var docsAwaiting = counts?.DocsAwaiting ?? 0;
            var failedJobs = counts?.FailedJobs ?? 0;
            var failedMail = counts?.FailedMail ?? 0;
            var pendingClaims = counts?.PendingClaims ?? 0;
            void Alert(string name, string title, int count, string href, string severity)
            {
                if (count > 0)
                    raw.Add(new RawNotification($"admin:{name}:{count}", "Admin", title,
                        $"{count} item(s) require attention.", href, severity, now));
            }
            Alert("documents-awaiting", "Documents awaiting HR review", docsAwaiting, "/admin/documents?status=RequiresReview", "warning");
            Alert("failed-jobs", "Failed background jobs", failedJobs, "/admin/health", "error");
            Alert("failed-mail", "Failed report emails", failedMail, "/admin/notifications?status=Failed", "error");
            Alert("pending-claims", "Claims awaiting decision", pendingClaims, "/admin/claims", "info");
        }

        return raw
            .OrderBy(x => x.Category switch { "Admin" => 0, "HR" => 1, _ => 2 })
            .ThenByDescending(x => x.At)
            .ToList();
    }

    private static string Humanize(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value;
        var chars = new List<char> { value[0] };
        for (var i = 1; i < value.Length; i++)
        {
            if (char.IsUpper(value[i]) && !char.IsUpper(value[i - 1])) chars.Add(' ');
            chars.Add(value[i]);
        }
        return new string(chars.ToArray());
    }
}
