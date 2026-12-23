using Microsoft.Extensions.DependencyInjection;
using TNI.Application.Abstractions.Email;

namespace TNI.API.Infrastructure;

public sealed class AuthenticationEmailDeliveryWorker(
    AuthenticationEmailDeliveryQueue queue,
    IServiceScopeFactory scopeFactory,
    ILogger<AuthenticationEmailDeliveryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Authentication email worker started.");
        await foreach (var message in queue.ReadAllAsync(stoppingToken))
        {
            for (var attempt = 1; attempt <= 3; attempt++)
            {
                try
                {
                    logger.LogInformation("Authentication email attempt. Kind={Kind} Attempt={Attempt} TraceId={TraceId}",
                        message.Kind, attempt, message.CorrelationId);
                    using var scope = scopeFactory.CreateScope();
                    var sender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
                    if (message.Kind == AuthenticationEmailKind.Verification)
                        await sender.SendVerificationEmailAsync(message.Recipient, message.Url, stoppingToken);
                    else
                        await sender.SendPasswordResetEmailAsync(message.Recipient, message.Url, stoppingToken);
                    logger.LogInformation("Authentication email SMTP accepted. Kind={Kind} TraceId={TraceId}",
                        message.Kind, message.CorrelationId);
                    break;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Authentication email failed. Kind={Kind} Attempt={Attempt} ExceptionType={ExceptionType} TraceId={TraceId}",
                        message.Kind, attempt, ex.GetType().Name, message.CorrelationId);
                    if (attempt == 3)
                        logger.LogCritical("Authentication email retries exhausted. Kind={Kind} TraceId={TraceId}",
                            message.Kind, message.CorrelationId);
                    else await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt)), stoppingToken);
                }
            }
        }
    }
}
