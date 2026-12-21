using MediatR;

namespace TNI.Application.Features.Assessment.Events;

public sealed record AssessmentCompletedNotification(
    Guid AssessmentId,
    Guid ApplicationId) : INotification;
