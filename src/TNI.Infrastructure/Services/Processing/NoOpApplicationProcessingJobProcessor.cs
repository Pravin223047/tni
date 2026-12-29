using TNI.Application.Abstractions.Processing;

namespace TNI.Infrastructure.Services.Processing;

/// <summary>Safe placeholder until Slice 3A-2b-ii-b2 wires verification, extraction and assessment.</summary>
public sealed class NoOpApplicationProcessingJobProcessor : IApplicationProcessingJobProcessor
{
    public Task<ProcessingJobOutcome> ProcessAsync(Guid applicationId, Guid jobId, Guid leaseToken, string correlationId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(ProcessingJobOutcome.Handled);
    }
}
