using Microsoft.Extensions.DependencyInjection;
using TNI.Application.Abstractions.Email;

namespace TNI.API.Infrastructure;

public sealed class AuthenticationEmailDeliveryWorker(
    AuthenticationEmailDeliveryQueue queue,
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<AuthenticationEmailDeliveryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Authentication email worker started.");
        await foreach (var message in queue.ReadAllAsync(stoppingToken))
        {
            logger.LogInformation("Authentication email dequeued. Kind={Kind} CorrelationId={CorrelationId}",
                message.Kind, message.CorrelationId);
            for (var attempt = 1; attempt <= 3; attempt++)
            {
                var stage = "ResolveSender";
                try
                {
                    logger.LogInformation("Authentication email attempt started. Kind={Kind} Attempt={Attempt} Stage={Stage} CorrelationId={CorrelationId}",
                        message.Kind, attempt, stage, message.CorrelationId);
                    using var scope = scopeFactory.CreateScope();
                    var sender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
                    stage = message.Kind == AuthenticationEmailKind.Verification
                        ? "SmtpVerificationSend"
                        : "SmtpPasswordResetSend";
                    logger.LogInformation("Authentication email sender resolved. Kind={Kind} Stage={Stage} CorrelationId={CorrelationId}",
                        message.Kind, stage, message.CorrelationId);
                    if (message.Kind == AuthenticationEmailKind.Verification)
                        await sender.SendVerificationEmailAsync(message.Recipient, message.Url, stoppingToken);
                    else
                        await sender.SendPasswordResetEmailAsync(message.Recipient, message.Url, stoppingToken);
                    logger.LogInformation("Authentication email SMTP accepted. Kind={Kind} Stage={Stage} CorrelationId={CorrelationId}",
                        message.Kind, stage, message.CorrelationId);
                    break;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    var safeDetails = AuthenticationEmailDiagnosticFormatter.Format(
                        ex, message.Recipient, message.Url,
                        configuration["EmailSettings:Password"], configuration["EmailSettings:SenderEmail"]);
                    logger.LogError("Authentication email delivery failed. Kind={Kind} Attempt={Attempt} Stage={Stage} ExceptionType={ExceptionType} Details={SanitizedExceptionDetails} CorrelationId={CorrelationId}",
                        message.Kind, attempt, stage, ex.GetType().Name, safeDetails, message.CorrelationId);
                    if (attempt == 3)
                        logger.LogCritical("Authentication email retries exhausted. Kind={Kind} Stage={Stage} CorrelationId={CorrelationId}",
                            message.Kind, stage, message.CorrelationId);
                    else await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt)), stoppingToken);
                }
            }
        }
    }
}
