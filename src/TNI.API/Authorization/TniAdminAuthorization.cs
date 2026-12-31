using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using TNI.Domain.Policies;

namespace TNI.API.Authorization;

/// <summary>Server-side gate: Admin requires BOTH the TniAdmin role and the single
/// hardcoded admin email claim, so a stray role assignment can never grant Admin.</summary>
public sealed class TniAdminRequirement : IAuthorizationRequirement { }

public sealed class TniAdminAuthorizationHandler : AuthorizationHandler<TniAdminRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, TniAdminRequirement requirement)
    {
        var email = context.User.FindFirstValue(ClaimTypes.Email)
            ?? context.User.FindFirstValue("email");
        if (context.User.IsInRole(TniAdminPolicy.AdminRole) && TniAdminPolicy.IsAdminEmail(email))
            context.Succeed(requirement);
        return Task.CompletedTask;
    }
}

/// <summary>HR claims access for HRReviewer, plus full-application access
/// for the exact Admin only (role + hardcoded email, server enforced).</summary>
public sealed class HrAccessRequirement : IAuthorizationRequirement { }

public sealed class HrAccessAuthorizationHandler : AuthorizationHandler<HrAccessRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, HrAccessRequirement requirement)
    {
        if (TniAdminPolicy.HasHrAccess(context.User))
            context.Succeed(requirement);
        return Task.CompletedTask;
    }
}
