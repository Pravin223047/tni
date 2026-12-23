using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using TNI.Infrastructure.Identity;

namespace TNI.API.Controllers;

[ApiController]
[Route("api/admin/identity")]
[Authorize(Roles = "TniAdmin")]
public sealed class AdminIdentityController : ControllerBase
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly ILogger<AdminIdentityController> _logger;
    public AdminIdentityController(UserManager<ApplicationUser> users, ILogger<AdminIdentityController> logger)
    { _users = users; _logger = logger; }

    public sealed record HrReviewerRoleRequest(bool Enabled);

    [HttpPut("users/{userId:guid}/hr-reviewer")]
    public async Task<IActionResult> SetHrReviewerRole(Guid userId, [FromBody] HrReviewerRoleRequest request)
    {
        var user = await _users.FindByIdAsync(userId.ToString());
        if (user is null) return NotFound();
        if (request.Enabled && (!user.EmailConfirmed || !user.IsCompanyEmailVerified))
            return Conflict(new ProblemDetails { Title = "The employee must have a verified company email before HR access can be granted.", Status = 409 });

        var hasRole = await _users.IsInRoleAsync(user, "HRReviewer");
        if (hasRole == request.Enabled)
            return Ok(new { userId, hrReviewer = hasRole, changed = false });

        var result = request.Enabled
            ? await _users.AddToRoleAsync(user, "HRReviewer")
            : await _users.RemoveFromRoleAsync(user, "HRReviewer");
        if (!result.Succeeded)
            return Problem("HR reviewer role assignment could not be completed.", statusCode: 500);

        var actorId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        _logger.LogWarning("HR reviewer role changed. TargetUserId={TargetUserId} Enabled={Enabled} ActorUserId={ActorUserId}",
            userId, request.Enabled, actorId);
        return Ok(new { userId, hrReviewer = request.Enabled, changed = true });
    }
}
