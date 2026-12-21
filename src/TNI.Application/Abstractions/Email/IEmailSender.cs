namespace TNI.Application.Abstractions.Email;

public interface IEmailSender
{
    Task SendVerificationEmailAsync(string recipient, string verificationUrl, CancellationToken cancellationToken);
}