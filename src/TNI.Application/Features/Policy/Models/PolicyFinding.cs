namespace TNI.Application.Features.Policy.Models;

public sealed class PolicyFinding

{

    public string Code { get; init; } = string.Empty;

    public string Rule { get; init; } = string.Empty;

    public string Message { get; init; } = string.Empty;

    public PolicyFindingSeverity Severity { get; init; }

}