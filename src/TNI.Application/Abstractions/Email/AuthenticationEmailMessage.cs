namespace TNI.Application.Abstractions.Email;

public enum AuthenticationEmailKind { Verification = 1, PasswordReset = 2 }

public sealed record AuthenticationEmailMessage(
    AuthenticationEmailKind Kind, string Recipient, string Url, string CorrelationId);

public interface IAuthenticationEmailQueue
{
    bool TryEnqueue(AuthenticationEmailMessage message);
}
