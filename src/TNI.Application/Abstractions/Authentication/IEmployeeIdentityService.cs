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

    Task<(Guid UserId, string Email, string Token)?> GeneratePasswordResetTokenAsync(
        string email,
        CancellationToken cancellationToken);

    Task<bool> ResetPasswordAsync(
        Guid userId,
        string token,
        string newPassword,
        CancellationToken cancellationToken);

    Task<(Guid UserId, string Email, string Token)?> GenerateEmailVerificationResendTokenAsync(
        string email,
        CancellationToken cancellationToken);
}