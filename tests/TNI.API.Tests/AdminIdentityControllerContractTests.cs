using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TNI.API.Controllers;

namespace TNI.API.Tests;

public sealed class AdminIdentityControllerContractTests
{
    [Fact]
    public void AdminRoleAssignment_RequiresTniAdmin_AndHasNoPublicRegistrationRoute()
    {
        var authorization = typeof(AdminIdentityController).GetCustomAttribute<AuthorizeAttribute>();
        Assert.NotNull(authorization);
        Assert.Equal("TniAdminOnly", authorization!.Policy);
        Assert.DoesNotContain(typeof(AdminIdentityController).GetMethods(BindingFlags.Public | BindingFlags.Instance),
            method => method.Name.Contains("Register", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void HrRoleAssignment_UsesExistingUserIdAndExplicitEnabledFlag()
    {
        var method = typeof(AdminIdentityController).GetMethod(nameof(AdminIdentityController.SetHrReviewerRole));
        Assert.NotNull(method);
        Assert.Contains(method!.GetCustomAttributes<HttpPutAttribute>(), x => x.Template == "users/{userId:guid}/hr-reviewer");
        Assert.Equal(typeof(AdminIdentityController.HrReviewerRoleRequest), method.GetParameters()[1].ParameterType);
    }
}
