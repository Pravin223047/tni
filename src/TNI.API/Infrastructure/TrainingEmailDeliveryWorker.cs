using Microsoft.Extensions.DependencyInjection;
using TNI.Application.Abstractions.Email;

namespace TNI.API.Infrastructure;

public sealed class TrainingEmailDeliveryWorker(
    TrainingEmailDeliveryQueue queue,
    IServiceScopeFactory scopeFactory,
    ILogger<TrainingEmailDeliveryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Training email worker started.");
        await foreach (var message in queue.ReadAllAsync(stoppingToken))
        {
            for (var attempt = 1; attempt <= 5; attempt++)
            {
                try
                {
                    using var scope = scopeFactory.CreateScope();
                    var sender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
                    await sender.SendClaimStatusEmailAsync(
                        message.Recipient, message.CcRecipient, message.Subject, message.Heading,
                        message.Intro, message.Details, message.ActionUrl,
                        message.AttachmentFileName, message.AttachmentContentType,
                        message.AttachmentBytes, stoppingToken);
                    logger.LogInformation(
                        "Training email sent. ApplicationNumber={ApplicationNumber} Attempt={Attempt}",
                        message.ApplicationNumber, attempt);
                    break;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    logger.LogWarning(ex,
                        "Training email delivery failed. ApplicationNumber={ApplicationNumber} Attempt={Attempt}",
                        message.ApplicationNumber, attempt);
                    if (attempt < 5)
                        await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt)), stoppingToken);
                }
            }
        }
    }
}
