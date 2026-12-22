using TNI.Domain.Entities;

namespace TNI.Application.Abstractions.Persistence;

public interface ITniApplicationWorkflowEventWriter
{
    Task AddAsync(TniApplicationWorkflowEvent workflowEvent, CancellationToken cancellationToken = default);
}
