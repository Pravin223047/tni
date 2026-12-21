namespace TNI.Application.Abstractions.Authentication;

public sealed record AuthenticatedEmployee(Guid UserId, string EmployeeId, string FullName, string Email, IReadOnlyList<string> Roles);

public interface IEmployeeLoginService
{
    Task<AuthenticatedEmployee?> AuthenticateAsync(string email, string password, CancellationToken cancellationToken);
}