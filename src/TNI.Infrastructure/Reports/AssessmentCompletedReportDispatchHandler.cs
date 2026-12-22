using MediatR;
using Microsoft.Extensions.Logging;
using TNI.Application.Abstractions.Reports;
using TNI.Application.Features.Assessment.Events;

namespace TNI.Infrastructure.Reports;

public sealed class AssessmentCompletedReportDispatchHandler(
    IReportDispatchQueue queue,
    ILogger<AssessmentCompletedReportDispatchHandler> logger)
    : INotificationHandler<AssessmentCompletedNotification>
{
    public async Task Handle(AssessmentCompletedNotification notification, CancellationToken cancellationToken)
    {
        await queue.EnqueueAsync(notification.AssessmentId, notification.ApplicationId, cancellationToken);
        logger.LogInformation(
            "Assessment report dispatch queued. AssessmentId={AssessmentId} ActorRole={ActorRole} CorrelationId={CorrelationId}",
            notification.AssessmentId, notification.ActorRole, notification.CorrelationId);
    }
}
