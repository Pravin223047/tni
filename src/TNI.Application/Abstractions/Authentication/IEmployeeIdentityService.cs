namespace TNI.Application.Abstractions.Authentication;

public enum EmailConfirmationStatus
{
    Confirmed,
    AlreadyVerified,
    Failed
}

public interface IEmployeeIdentityService
{
    Task<Guid> RegisterEmployeeAsync(string employeeId, string fullName, string email, string password, CancellationToken cancellationToken);

    Task<string> GenerateEmailConfirmationTokenAsync(Guid userId, CancellationToken cancellationToken);
    Task<EmailConfirmationStatus> ConfirmEmailAsync(
        Guid userId,
        string token,
        CancellationToken cancellationToken);
}