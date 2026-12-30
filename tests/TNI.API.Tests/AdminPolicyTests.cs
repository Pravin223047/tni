using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using TNI.API.Controllers;
using TNI.Domain.Policies;

namespace TNI.API.Tests;

public sealed class AdminPolicyTests
{
    [Theory]
    [InlineData("admin.tni@yash.com", true)]
    [InlineData("ADMIN.TNI@YASH.COM", true)]
    [InlineData("pravin.kshirsagar@yash.com", false)]
    [InlineData(null, false)]
    public void OnlyHardcodedAdminEmail(string? email, bool expected) =>
        Assert.Equal(expected, TniAdminPolicy.IsAdminEmail(email));

    [Fact]
    public void AdminController_RequiresAdminOnlyPolicy()
    {
        var auth = typeof(AdminController).GetCustomAttribute<AuthorizeAttribute>();
        Assert.Equal(TniAdminPolicy.AuthorizationPolicy, auth?.Policy);
    }
}
