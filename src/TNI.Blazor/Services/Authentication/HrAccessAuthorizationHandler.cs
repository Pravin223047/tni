using Microsoft.AspNetCore.Authorization;
using TNI.Domain.Policies;

namespace TNI.Blazor.Services.Authentication;

/// <summary>HR pages for HRReviewer, plus full-application access for the
/// exact Admin only (TniAdmin role + hardcoded admin email). The API
/// enforces the same policy server-side on every HR endpoint.</summary>
public sealed class HrAccessRequirement : IAuthorizationRequirement { }

public sealed class HrAccessAuthorizationHandler : AuthorizationHandler<HrAccessRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context, HrAccessRequirement requirement)
    {
        if (TniAdminPolicy.HasHrAccess(context.User))
            context.Succeed(requirement);
        return Task.CompletedTask;
    }
}
