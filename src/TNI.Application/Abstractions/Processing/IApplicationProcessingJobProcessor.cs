namespace TNI.Application.Abstractions.Processing;

/// <summary>Internal application-processing step. The real document pipeline is supplied by a later slice.</summary>
public interface IApplicationProcessingJobProcessor
{
    Task<ProcessingJobOutcome> ProcessAsync(Guid applicationId, Guid jobId, Guid leaseToken, string correlationId, CancellationToken cancellationToken);
}

public enum ProcessingJobOutcome
{
    Handled = 0,
    Failed = 1
}
