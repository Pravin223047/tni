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
    public async Task<IActionResult> SearchUsers([FromQuery] string? search = null, [FromQuery] int take = 50, CancellationToken cancellationToken = default)
    {
        take = Math.Clamp(take, 1, 100);
        var query = _users.Users.AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(user => user.Email!.Contains(term) || user.FullName.Contains(term) || user.EmployeeId!.Contains(term));
        }

        var users = await query.OrderBy(user => user.FullName).Take(take).ToListAsync(cancellationToken);
        var results = new List<object>(users.Count);
        foreach (var user in users)
        {
            results.Add(new
            {
                user.Id,
                user.FullName,
                user.Email,
                user.EmployeeId,
                user.EmailConfirmed,
                user.IsCompanyEmailVerified,
                hrReviewer = await _users.IsInRoleAsync(user, "HRReviewer")
            });
        }
        return Ok(results);
    }

    [HttpPut("users/{userId:guid}/hr-reviewer")]
    public async Task<IActionResult> SetHrReviewerRole(Guid userId, [FromBody] HrReviewerRoleRequest request, CancellationToken cancellationToken)
    {
        var user = await _users.FindByIdAsync(userId.ToString());
        if (user is null) return NotFound();
        if (TniAdminPolicy.IsAdminEmail(user.Email)) return Conflict(new ProblemDetails { Title = "The administrator account cannot be changed here.", Status = 409 });
        if (request.Enabled && (!user.EmailConfirmed || !user.IsCompanyEmailVerified))
            return Conflict(new ProblemDetails { Title = "The employee must have a verified company email before HR access can be granted.", Status = 409 });

        var hasRole = await _users.IsInRoleAsync(user, "HRReviewer");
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
