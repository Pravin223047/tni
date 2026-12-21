namespace TNI.Application.Abstractions.Authentication;

public interface IJwtTokenService
{
    Task<string> GenerateTokenAsync(AuthenticatedEmployee authenticatedEmployee);
} 