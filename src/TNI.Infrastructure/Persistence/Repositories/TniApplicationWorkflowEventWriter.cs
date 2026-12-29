using Microsoft.EntityFrameworkCore;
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

    public Task<bool> ExistsAsync(Guid applicationId, string eventType, string remarksContains, CancellationToken cancellationToken = default) =>
        db.TniApplicationWorkflowEvents.AsNoTracking().AnyAsync(x =>
            x.ApplicationId == applicationId && x.EventType == eventType &&
            x.Remarks != null && x.Remarks.Contains(remarksContains), cancellationToken);

    public Task<TniApplicationWorkflowEvent?> GetLatestAsync(Guid applicationId, string eventType, CancellationToken cancellationToken = default) =>
        db.TniApplicationWorkflowEvents.AsNoTracking()
            .Where(x => x.ApplicationId == applicationId && x.EventType == eventType)
            .OrderByDescending(x => x.OccurredAtUtc).FirstOrDefaultAsync(cancellationToken);
}
