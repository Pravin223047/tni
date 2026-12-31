using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TNI.Infrastructure.Identity;
using TNI.Domain.Entities;
using TNI.Domain.Policies;
using TNI.Infrastructure.Persistence.Context;
using System.Security.Claims;

namespace TNI.API.Controllers;

[ApiController]
[Route("api/admin/identity")]
[Route("api/admin/identity-access")]
[Authorize(Policy = TNI.Domain.Policies.TniAdminPolicy.AuthorizationPolicy)]
public sealed class AdminIdentityController : ControllerBase
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly TNIIntelligenceDbContext _db;
    private readonly ILogger<AdminIdentityController> _logger;
    public AdminIdentityController(UserManager<ApplicationUser> users, TNIIntelligenceDbContext db, ILogger<AdminIdentityController> logger)
    { _users = users; _db = db; _logger = logger; }

    public sealed record HrReviewerRoleRequest(bool Enabled);


    [HttpGet("users")]
    public async Task<IActionResult> SearchUsers([FromQuery] string? search = null,
        [FromQuery] string? role = null, [FromQuery] string? verified = null,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 10, 50);
        var query = _users.Users.AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            foreach (var token in search.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(6))
            {
                var term = token;
                query = query.Where(user => user.Email!.Contains(term) || user.FullName.Contains(term) || user.EmployeeId!.Contains(term));
            }
        }
        // verified= (empty) means no filter, not a binding failure.
        // verified=false is NOT(both), matching "Verification required".
        if (bool.TryParse(verified, out var verifiedValue))
            query = verifiedValue
                ? query.Where(user => user.EmailConfirmed && user.IsCompanyEmailVerified)
                : query.Where(user => !(user.EmailConfirmed && user.IsCompanyEmailVerified));
        if (!string.IsNullOrWhiteSpace(role))
        {
            var roleName = role.Trim();
            query = from user in query
                    join ur in _db.UserRoles on user.Id equals ur.UserId
                    join r in _db.Roles on ur.RoleId equals r.Id
                    where r.Name == roleName
                    select user;
        }
        var total = await query.CountAsync(cancellationToken);
        var users = await query.AsNoTracking().OrderBy(user => user.FullName)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(user => new { user.Id, user.FullName, user.Email, user.EmployeeId,
                user.EmailConfirmed, user.IsCompanyEmailVerified })
            .ToListAsync(cancellationToken);
        // One query for the page's HR reviewers (was a per-row role check).
        var userIds = users.Select(u => u.Id).ToList();
        var hrUserIds = (await (from ur in _db.UserRoles.AsNoTracking()
                                join r in _db.Roles.AsNoTracking() on ur.RoleId equals r.Id
                                where r.Name == "HRReviewer" && userIds.Contains(ur.UserId)
                                select ur.UserId).ToListAsync(cancellationToken)).ToHashSet();
        var results = users.Select(user => new
        {
            user.Id,
            user.FullName,
            user.Email,
            user.EmployeeId,
            user.EmailConfirmed,
            user.IsCompanyEmailVerified,
            hrReviewer = hrUserIds.Contains(user.Id)
        }).ToList();
        return Ok(new { items = results, total, page, pageSize });
    }

    [HttpPut("users/{userId:guid}/hr-reviewer")]
    public async Task<IActionResult> SetHrReviewerRole(Guid userId, [FromBody] HrReviewerRoleRequest request, CancellationToken cancellationToken)
    {
        var user = await _users.FindByIdAsync(userId.ToString());
        if (user is null) return NotFound();
        if (TniAdminPolicy.IsAdminEmail(user.Email)) return Conflict(new ProblemDetails { Title = "The administrator account cannot be changed here.", Status = 409 });
        if (request.Enabled && (!user.EmailConfirmed || !user.IsCompanyEmailVerified))
            return Conflict(new ProblemDetails { Title = "The employee must have a verified company email before HR access can be granted.", Status = 409 });

        var hasRole = await (from ur in _db.UserRoles.AsNoTracking()
                             join r in _db.Roles.AsNoTracking() on ur.RoleId equals r.Id
                             where ur.UserId == user.Id && r.Name == "HRReviewer"
                             select ur.UserId).AnyAsync(cancellationToken);
        if (hasRole == request.Enabled)
            return Ok(new { userId, hrReviewer = hasRole, changed = false });

        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
        var result = request.Enabled
            ? await _users.AddToRoleAsync(user, "HRReviewer")
            : await _users.RemoveFromRoleAsync(user, "HRReviewer");
        if (!result.Succeeded)
            return Problem("HR reviewer role assignment could not be completed.", statusCode: 500);
        _db.TniAdminAuditLogs.Add(TniAdminAuditLog.Create(request.Enabled ? "GrantHrReviewer" : "RevokeHrReviewer", user.Email ?? userId.ToString(), User.FindFirstValue(ClaimTypes.Email) ?? TniAdminPolicy.AdminEmail));
        await _db.SaveChangesAsync(cancellationToken); await tx.CommitAsync(cancellationToken);

        var actorId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        _logger.LogWarning("HR reviewer role changed. TargetUserId={TargetUserId} Enabled={Enabled} ActorUserId={ActorUserId}",
            userId, request.Enabled, actorId);
        return Ok(new { userId, hrReviewer = request.Enabled, changed = true });
    }
}
