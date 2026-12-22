using TNI.Domain.Entities;

namespace TNI.Application.Abstractions.Processing;

public interface IApplicationProcessingEnqueuer
{
    Task<bool> EnqueueWhenReadyAsync(TniApplication application, CancellationToken cancellationToken = default);
}
