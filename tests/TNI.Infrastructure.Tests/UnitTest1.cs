using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.Extensions.Configuration;
using TNI.Application.Abstractions.Authentication;
using TNI.Infrastructure.Services.Authentication;

namespace TNI.Infrastructure.Tests;

public sealed class JwtRoleClaimTests
{
    [Fact]
    public async Task GenerateToken_PreservesEmployeeAndHrReviewerRolesTogether()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:SecretKey"] = "this-is-a-test-signing-key-with-at-least-32-bytes",
            ["Jwt:Issuer"] = "TNI.Tests",
            ["Jwt:Audience"] = "TNI.Tests.Client",
            ["Jwt:ExpiryMinutes"] = "30"
        }).Build();
        var service = new JwtTokenService(configuration);
        var employee = new AuthenticatedEmployee(Guid.NewGuid(), "EMP001", "Test Employee", "employee@yash.com",
            new[] { "Employee", "HRReviewer" });

        var token = await service.GenerateTokenAsync(employee);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
        var roles = jwt.Claims.Where(x => x.Type == ClaimTypes.Role).Select(x => x.Value).ToArray();

        Assert.Contains("Employee", roles);
        Assert.Contains("HRReviewer", roles);
    }
}
