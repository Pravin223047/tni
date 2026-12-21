using TNI.Application.Features.Policy.Models;

namespace TNI.Application.Abstractions.Policy;

public interface IPolicyEvaluator

{

    PolicyEvaluationResult Evaluate(PolicyEvaluationRequest request);

    Task<PolicyEvaluationResult> EvaluateAsync(PolicyEvaluationRequest request, CancellationToken cancellationToken = default);

}