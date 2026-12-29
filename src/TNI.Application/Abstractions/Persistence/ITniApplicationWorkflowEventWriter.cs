using TNI.Domain.Entities;

namespace TNI.Application.Abstractions.Persistence;

public interface ITniApplicationWorkflowEventWriter
{
    Task AddAsync(TniApplicationWorkflowEvent workflowEvent, CancellationToken cancellationToken = default);
    Task<bool> ExistsAsync(Guid applicationId, string eventType, string remarksContains, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);
    Task<TniApplicationWorkflowEvent?> GetLatestAsync(Guid applicationId, string eventType, CancellationToken cancellationToken = default) =>
        Task.FromResult<TniApplicationWorkflowEvent?>(null);
}
