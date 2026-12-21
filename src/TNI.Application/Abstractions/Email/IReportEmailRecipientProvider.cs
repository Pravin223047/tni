namespace TNI.Application.Abstractions.Email;

public interface IReportEmailRecipientProvider
{
    Task<ReportEmailRecipient> GetEmployeeRecipientAsync(Guid applicationId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ReportEmailRecipient>> GetAuthorizedHrRecipientsAsync(CancellationToken cancellationToken = default);
}
