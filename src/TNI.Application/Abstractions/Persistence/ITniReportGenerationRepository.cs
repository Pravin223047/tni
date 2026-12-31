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
 // Batch: all report generations for an assessment in one query.
 async Task<IReadOnlyList<TniReportGeneration>> GetByAssessmentIdAsync(Guid assessmentId, CancellationToken cancellationToken = default)
 {
     var rows = new List<TniReportGeneration>();
     foreach (var type in Enum.GetValues<TniReportType>())
         if (await GetAsync(assessmentId, type, cancellationToken) is { } row) rows.Add(row);
     return rows;
 }
}
