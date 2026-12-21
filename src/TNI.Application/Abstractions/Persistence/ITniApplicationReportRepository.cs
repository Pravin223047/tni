using TNI.Domain.Entities;

namespace TNI.Application.Abstractions.Persistence;

public interface ITniApplicationReportRepository
{
    Task AddAsync(
        TniApplicationReport report,
        CancellationToken cancellationToken = default);

    Task<TniApplicationReport?> GetByIdAsync(
        Guid reportId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TniApplicationReport>> GetByApplicationIdAsync(
        Guid applicationId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TniApplicationReport>> GetByAssessmentIdAsync(
        Guid assessmentId,
        CancellationToken cancellationToken = default);
}
