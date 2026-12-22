using TNI.Application.Abstractions.Persistence;
using TNI.Domain.Entities;
using TNI.Infrastructure.Persistence.Context;

namespace TNI.Infrastructure.Persistence.Repositories;

public sealed class TniApplicationWorkflowEventWriter(TNIIntelligenceDbContext db)
    : ITniApplicationWorkflowEventWriter
{
    public async Task AddAsync(TniApplicationWorkflowEvent workflowEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workflowEvent);
        await db.TniApplicationWorkflowEvents.AddAsync(workflowEvent, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }
}
