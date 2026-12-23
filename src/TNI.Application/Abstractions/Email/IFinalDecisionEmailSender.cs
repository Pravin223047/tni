namespace TNI.Application.Abstractions.Email;

public interface IFinalDecisionEmailSender
{
    Task SendAsync(FinalDecisionEmailMessage message, CancellationToken cancellationToken = default);
}
