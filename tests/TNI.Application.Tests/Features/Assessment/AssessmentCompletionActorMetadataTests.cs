using TNI.Application.Features.Assessment.Events;

namespace TNI.Application.Tests.Features.Assessment;

public sealed class AssessmentCompletionActorMetadataTests
{
    [Fact]
    public void Notification_PreservesSystemActorAndCorrelation()
    {
        var assessmentId = Guid.NewGuid();
        var applicationId = Guid.NewGuid();
        const string correlationId = "worker-correlation-123";

        var notification = new AssessmentCompletedNotification(
            assessmentId, applicationId, "System", correlationId);

        Assert.Equal(assessmentId, notification.AssessmentId);
        Assert.Equal(applicationId, notification.ApplicationId);
        Assert.Equal("System", notification.ActorRole);
        Assert.Equal(correlationId, notification.CorrelationId);
    }
}
