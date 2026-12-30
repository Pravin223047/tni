using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using TNI.API.Controllers;
using Xunit;

namespace TNI.API.Tests;

public sealed class AdminIdentitySearchContractTests
{
    [Fact]
    public void SearchUsers_RequiresTniAdmin()
    {
        var authorization = typeof(AdminIdentityController).GetCustomAttribute<AuthorizeAttribute>();
        Assert.Equal("TniAdminOnly", authorization?.Policy);
        Assert.NotNull(typeof(AdminIdentityController).GetMethod(nameof(AdminIdentityController.SearchUsers)));
    }
}
