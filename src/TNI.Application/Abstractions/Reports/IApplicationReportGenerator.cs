namespace TNI.Application.Abstractions.Reports;

public interface IApplicationReportGenerator
{
    Task<byte[]> GenerateEmployeeReportAsync(
        Guid assessmentId,
        CancellationToken cancellationToken = default);
    Task<byte[]> GenerateHrReportAsync(
        Guid assessmentId,
        CancellationToken cancellationToken = default);
}