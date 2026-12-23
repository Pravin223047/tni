using TNI.Blazor.Services.Authentication;

namespace TNI.API.Tests;

public sealed class Issue1AuthenticationPolicyTests
{
    [Theory]
    [InlineData("/dashboard", "/dashboard")]
    [InlineData("/applications", "/applications")]
    [InlineData("/admin/identity/users", "/admin/identity/users")]
    [InlineData("/hr/claims", "/hr/claims")]
    [InlineData("/hr/claims/632eed19-c0f7-49f7-98a0-873331b2ec95", "/hr/claims/632eed19-c0f7-49f7-98a0-873331b2ec95")]
    [InlineData("//evil.example", "/dashboard")]
    [InlineData("https://evil.example", "/dashboard")]
    [InlineData("/\\evil.example", "/dashboard")]
    public void ReturnUrl_policy_accepts_only_local_paths(string input, string expected)
        => Assert.Equal(expected, LocalReturnUrlPolicy.Validate(input));

    [Fact]
    public void ReturnUrl_query_lookup_is_case_insensitive()
    {
        var query = new Dictionary<string, Microsoft.Extensions.Primitives.StringValues>
        { ["ReturnUrl"] = "/admin/identity/users" };
        Assert.Equal("/admin/identity/users", LocalReturnUrlPolicy.ReadQueryValue(query, "returnUrl"));
    }

    [Fact]
    public void Token_lifetime_is_never_negative_for_expired_token()
    {
        var token = new System.IdentityModel.Tokens.Jwt.JwtSecurityToken(
            expires: DateTime.UtcNow.AddMinutes(-1));
        var encoded = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().WriteToken(token);
        Assert.True(AccessTokenLifetime.GetRemainingLifetime(encoded) <= TimeSpan.Zero);
    }
}
