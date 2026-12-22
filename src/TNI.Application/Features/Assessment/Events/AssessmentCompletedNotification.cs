using MediatR;

namespace TNI.Application.Features.Assessment.Events;

/// <summary>Assessment completion signal. Actor metadata is propagated to downstream audit/dispatch handlers.</summary>
public sealed record AssessmentCompletedNotification(
    Guid AssessmentId,
    Guid ApplicationId,
    string ActorRole = "System",
    string CorrelationId = "") : INotification;
