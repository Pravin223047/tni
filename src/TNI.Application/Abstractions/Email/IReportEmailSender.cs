namespace TNI.Application.Abstractions.Email;

public interface IReportEmailSender
{
    Task SendReportAsync(ReportEmailMessage message, CancellationToken cancellationToken = default);
}
