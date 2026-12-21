using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TNI.Application.Abstractions.Persistence;
using TNI.Domain.Enums;

namespace TNI.Infrastructure.Services.Submissions;

/// <summary>
/// Reports old submitted applications that do not yet have all required current documents.
/// This worker is intentionally read-only: it never deletes applications, metadata, or blobs.
/// </summary>
public sealed class IncompleteSubmissionMonitorWorker : BackgroundService
{
    private const int BatchSize = 50;
    private static readonly TimeSpan SubmissionAgeThreshold = TimeSpan.FromHours(24);
    private static readonly TimeSpan PollingInterval = TimeSpan.FromHours(1);
    private static readonly TniDocumentType[] RequiredDocumentTypes =
    [
        TniDocumentType.SponsorshipApprovalLetter,
        TniDocumentType.BankStatement,
        TniDocumentType.ExamPaymentReceipt,
        TniDocumentType.ExamCertificate
    ];

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<IncompleteSubmissionMonitorWorker> _logger;

    public IncompleteSubmissionMonitorWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<IncompleteSubmissionMonitorWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Incomplete submission monitor started. Threshold: {ThresholdHours} hours.",
            SubmissionAgeThreshold.TotalHours);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ScanAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Incomplete submission monitoring scan failed.");
            }

            try
            {
                await Task.Delay(PollingInterval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }

        _logger.LogInformation("Incomplete submission monitor stopped.");
    }

    private async Task ScanAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<ITniApplicationRepository>();
        var cutoff = DateTime.UtcNow.Subtract(SubmissionAgeThreshold);
        var candidates = await repository.GetStaleIncompleteSubmissionsAsync(
            cutoff, BatchSize, cancellationToken);

        foreach (var application in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var currentTypes = application.Documents
                .Where(document => document.IsCurrent)
                .Select(document => document.DocumentType)
                .ToHashSet();
            var missing = RequiredDocumentTypes.Where(type => !currentTypes.Contains(type)).ToArray();
            if (missing.Length == 0)
                continue;

            _logger.LogWarning(
                "Incomplete submission detected. ApplicationId: {ApplicationId}; ApplicationNumber: {ApplicationNumber}; AgeHours: {AgeHours}; MissingDocumentTypes: {MissingDocumentTypes}. No data was changed.",
                application.Id,
                application.ApplicationNumber,
                Math.Round((DateTime.UtcNow - application.CreatedAt).TotalHours, 1),
                string.Join(",", missing));
        }

        if (candidates.Count > 0)
            _logger.LogInformation("Incomplete submission scan inspected {CandidateCount} old submitted applications.", candidates.Count);
    }
}
