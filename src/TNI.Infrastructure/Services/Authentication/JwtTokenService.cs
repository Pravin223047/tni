using System.IdentityModel.Tokens.Jwt;

using System.Security.Claims;

using System.Text;

using Microsoft.Extensions.Configuration;

using Microsoft.IdentityModel.Tokens;

using TNI.Application.Abstractions.Authentication;

namespace TNI.Infrastructure.Services.Authentication;

public sealed class JwtTokenService : IJwtTokenService

{

    private readonly IConfiguration _configuration;

    public JwtTokenService(IConfiguration configuration)

    {

        _configuration = configuration;

    }

    public Task<string> GenerateTokenAsync(

        AuthenticatedEmployee employee)

    {

        var secret = _configuration["Jwt:SecretKey"]

            ?? throw new InvalidOperationException(

                "JWT signing key is not configured.");

        var keyBytes = Encoding.UTF8.GetBytes(secret);

        if (keyBytes.Length < 32)

        {

            throw new InvalidOperationException(

                "JWT signing key must contain at least 32 bytes.");

        }

        var issuer = _configuration["Jwt:Issuer"]

            ?? throw new InvalidOperationException("JWT issuer is missing.");

        var audience = _configuration["Jwt:Audience"]

            ?? throw new InvalidOperationException("JWT audience is missing.");

        var expiryMinutes = _configuration.GetValue<int>(

            "Jwt:ExpiryMinutes", 480);

        if (expiryMinutes <= 0)

            throw new InvalidOperationException(

                "JWT expiry must be greater than zero.");

        var claims = new List<Claim>

        {

            new(JwtRegisteredClaimNames.Sub, employee.UserId.ToString()),

            new(ClaimTypes.NameIdentifier, employee.UserId.ToString()),

            new(ClaimTypes.Name, employee.FullName),

            new(ClaimTypes.Email, employee.Email),

            new("employeeId", employee.EmployeeId)

        };

        foreach (var role in employee.Roles)

        {

            claims.Add(new Claim(ClaimTypes.Role, role));

        }

        var signingKey = new SymmetricSecurityKey(keyBytes);

        var credentials = new SigningCredentials(

            signingKey,

            SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(

            issuer: issuer,

            audience: audience,

            claims: claims,

            notBefore: DateTime.UtcNow,

            expires: DateTime.UtcNow.AddMinutes(expiryMinutes),

            signingCredentials: credentials);

        return Task.FromResult(

            new JwtSecurityTokenHandler().WriteToken(token));

    }

}