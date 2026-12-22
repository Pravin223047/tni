namespace TNI.Application.Abstractions.Authentication;

public sealed record AuthenticatedEmployee(Guid UserId, string EmployeeId, string FullName, string Email, IReadOnlyList<string> Roles);

public enum EmployeeLoginStatus
{
    InvalidCredentials = 0,
    EmailUnconfirmed = 1,
    Succeeded = 2
}

public sealed record EmployeeLoginResult(EmployeeLoginStatus Status, AuthenticatedEmployee? Employee = null);

public interface IEmployeeLoginService
{
    Task<EmployeeLoginResult> AuthenticateAsync(string email, string password, CancellationToken cancellationToken);
}
