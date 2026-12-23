using TNI.Application.Features.FinalDecisions.Models;

namespace TNI.Application.Abstractions.Reports;

public interface IFinalDecisionPdfGenerator
{
    Task<byte[]> GenerateAsync(
        FinalDecisionPdfData data,
        CancellationToken cancellationToken = default);
}
