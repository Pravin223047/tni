using TNI.Domain.Entities;
using TNI.Domain.Enums;
namespace TNI.Application.Abstractions.Persistence;
public interface ITniReportGenerationRepository
{
 Task<TniReportGeneration> GetOrCreateAsync(Guid applicationId, Guid assessmentId, TniReportType reportType, CancellationToken cancellationToken = default);
 Task<bool> TryClaimAsync(Guid generationId, CancellationToken cancellationToken = default);
 Task MarkCompletedAsync(Guid generationId, CancellationToken cancellationToken = default);
 Task MarkFailedAsync(Guid generationId, string errorCode, CancellationToken cancellationToken = default);
 Task<TniReportGeneration?> GetAsync(Guid assessmentId, TniReportType reportType, CancellationToken cancellationToken = default);
}
