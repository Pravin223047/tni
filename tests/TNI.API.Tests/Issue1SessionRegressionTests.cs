using TNI.Blazor.Services.Authentication;

namespace TNI.API.Tests;

public sealed class Issue1SessionRegressionTests
{
    [Theory]
    [InlineData("/dashboard", "/dashboard")]
    [InlineData("/applications", "/applications")]
    [InlineData("/admin/identity/users", "/admin/identity/users")]
    [InlineData("/hr/claims", "/hr/claims")]
    [InlineData("/hr/claims/632eed19-c0f7-49f7-98a0-873331b2ec95", "/hr/claims/632eed19-c0f7-49f7-98a0-873331b2ec95")]
    public void Validate_preserves_safe_local_routes(string candidate, string expected)
    {
        Assert.Equal(expected, LocalReturnUrlPolicy.Validate(candidate));
    }

    [Theory]
    [InlineData("https://example.com")]
    [InlineData("//example.com")]
    [InlineData("/\\\\example.com")]
    [InlineData("/safe\\\\evil")]
    public void Validate_rejects_external_or_unsafe_routes(string candidate)
    {
        Assert.Equal("/dashboard", LocalReturnUrlPolicy.Validate(candidate));
    }

    [Fact]
    public void ReadQueryValue_is_case_insensitive()
    {
        var query = new Dictionary<string, Microsoft.Extensions.Primitives.StringValues>
        {
            ["ReturnUrl"] = "/admin/identity/users"
        };

        Assert.Equal("/admin/identity/users",
            LocalReturnUrlPolicy.ReadQueryValue(query, "returnUrl"));
    }
}
