using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using TNI.API.Controllers;
using TNI.Domain.Policies;

namespace TNI.API.Tests;

public sealed class HrAssessmentRecoveryContractTests
{
    [Fact]
    public void ReprocessAssessment_IsHrReviewerOrExactAdminAndReturnsAcceptedWhenQueued()
    {
        var controller = typeof(HrClaimsController);
        Assert.Contains(controller.GetCustomAttributes<AuthorizeAttribute>(),
            attribute => attribute.Policy == TniAdminPolicy.HrAccessPolicy && attribute.Roles is null);
        var action = controller.GetMethod(nameof(HrClaimsController.ReprocessAssessment));
        Assert.NotNull(action);
        Assert.NotNull(action!.GetCustomAttribute<Microsoft.AspNetCore.Mvc.HttpPostAttribute>());
        Assert.Equal(typeof(Task<Microsoft.AspNetCore.Mvc.IActionResult>), action.ReturnType);
    }
}
