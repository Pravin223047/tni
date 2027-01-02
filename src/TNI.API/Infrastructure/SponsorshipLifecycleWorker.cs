using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TNI.Application.Abstractions.Email;
using TNI.Application.Features.Training;
using TNI.Domain.Entities;
using TNI.Domain.Enums;
using TNI.Infrastructure.Identity;
using TNI.Infrastructure.Persistence.Context;

namespace TNI.API.Infrastructure;

/// <summary>
/// Sponsorship lifecycle automation:
/// 1) polls the monitored mailbox for employee acknowledgement replies,
///    AI-classifies them with deterministic safeguards, and activates the
///    sponsorship only on a clear acknowledgement from the employee;
/// 2) cancels issued/active sponsorships automatically once their
///    60-day active period ends without a linked claim.
/// </summary>
public sealed class SponsorshipLifecycleWorker(
    IServiceScopeFactory scopeFactory,
    TrainingEmailDeliveryQueue emailQueue,
    IConfiguration configuration,
    ILogger<SponsorshipLifecycleWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var pollSeconds = Math.Clamp(
            configuration.GetValue("SponsorshipAcknowledgement:PollIntervalSeconds", 60), 15, 3600);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CancelExpiredAsync(stoppingToken);
                await DetectAcknowledgementsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogError(ex, "Sponsorship lifecycle iteration failed.");
            }
            await Task.Delay(TimeSpan.FromSeconds(pollSeconds), stoppingToken);
        }
    }

    internal async Task CancelExpiredAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TNIIntelligenceDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var now = DateTime.UtcNow;
        var expired = await db.TrainingApplications
            .Include(x => x.Participants).Include(x => x.Events)
            .Where(x => (x.Status == TrainingApplicationStatus.Approved ||
                         x.Status == TrainingApplicationStatus.SponsorshipActive) &&
                        x.SponsorshipExpiresAt != null && x.SponsorshipExpiresAt <= now &&
                        x.LinkedClaimApplicationId == null)
            .Take(100).ToListAsync(ct);
        foreach (var application in expired)
        {
            var from = application.Status.ToString();
            if (!application.CancelExpiredSponsorship(now)) continue;
            db.TrainingApplicationEvents.Add(TrainingApplicationEvent.Create(
                application.Id, "SponsorshipCancelled", from, application.Status.ToString(),
                null, "System", application.SponsorshipCancellationReason));
            await db.SaveChangesAsync(ct);
            var owner = await users.FindByIdAsync(application.EmployeeUserId.ToString());
            if (!string.IsNullOrWhiteSpace(owner?.Email))
                Enqueue(owner.Email, configuration["ReportEmail:HrEmail"],
                    $"Sponsorship Letter Cancelled — {application.CertificationName}",
                    "Sponsorship Letter Cancelled",
                    "The sponsorship letter was Active only for 60 days from the date of issue and has been cancelled automatically because the reimbursement claim was not started within that period.",
                    application, owner);
            logger.LogInformation(
                "Sponsorship cancelled after 60 days. ApplicationNumber={ApplicationNumber} Reference={Reference}",
                application.ApplicationNumber, application.SponsorshipReference);
        }
    }

    internal async Task DetectAcknowledgementsAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var mailbox = scope.ServiceProvider.GetRequiredService<ISponsorshipAcknowledgementMailbox>();
        if (!mailbox.IsConfigured)
        {
            logger.LogDebug("Sponsorship acknowledgement mailbox is not configured; reply detection skipped.");
            return;
        }
        var db = scope.ServiceProvider.GetRequiredService<TNIIntelligenceDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var classifier = scope.ServiceProvider.GetRequiredService<ISponsorshipAcknowledgementClassifier>();
        var pending = await db.TrainingApplications
            .Include(x => x.Participants).Include(x => x.Events)
            .Where(x => x.Status == TrainingApplicationStatus.Approved &&
                        x.SponsorshipReference != null)
            .ToListAsync(ct);
        if (pending.Count == 0) return;

        var emails = await mailbox.ReadUnreadAsync(ct);
        foreach (var email in emails)
        {
            var application = pending.FirstOrDefault(x =>
                Matches(x, email));
            if (application is null) continue;
            var owner = await users.FindByIdAsync(application.EmployeeUserId.ToString());
            if (owner?.Email is null ||
                !string.Equals(owner.Email.Trim(), email.FromEmail.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                logger.LogWarning(
                    "Sponsorship acknowledgement reply ignored: sender does not match employee. ApplicationNumber={ApplicationNumber}",
                    application.ApplicationNumber);
                continue;
            }
            if (await db.TrainingApplications.AnyAsync(
                    x => x.SponsorshipAcknowledgementMessageId == email.MessageId, ct))
            {
                await mailbox.MarkReadAsync(email.MessageId, ct);
                continue;
            }
            var decision = await classifier.ClassifyAsync(
                email.Subject, email.Body, application.CertificationName, ct);
            if (!decision.IsAcknowledgement)
            {
                logger.LogInformation(
                    "Sponsorship reply was not an acknowledgement. ApplicationNumber={ApplicationNumber} Reason={Reason}",
                    application.ApplicationNumber, decision.Reason);
                continue;
            }
            var from = application.Status.ToString();
            try
            {
                application.AcknowledgeSponsorship(email.ReceivedAtUtc, email.MessageId, decision.Method);
            }
            catch (InvalidOperationException ex)
            {
                logger.LogWarning(ex,
                    "Sponsorship acknowledgement could not activate application {ApplicationNumber}.",
                    application.ApplicationNumber);
                continue;
            }
            db.TrainingApplicationEvents.Add(TrainingApplicationEvent.Create(
                application.Id, "SponsorshipAcknowledged", from, application.Status.ToString(),
                null, "Employee (email acknowledgement)",
                $"{decision.Method}: {decision.Reason} Confidence {decision.Confidence:P0}."));
            await db.SaveChangesAsync(ct);
            await mailbox.MarkReadAsync(email.MessageId, ct);
            pending.Remove(application);
            Enqueue(owner.Email, configuration["ReportEmail:HrEmail"],
                $"Sponsorship Letter Active — {application.CertificationName}",
                "Sponsorship Letter Active",
                $"Your email acknowledgement was detected and the sponsorship letter is now Active until {application.SponsorshipExpiresAt:dd/MM/yyyy} (60 days from the date of issue). Submit the Active Sponsorship Letter in the claim annexure file when claiming reimbursement.",
                application, owner);
            logger.LogInformation(
                "Sponsorship activated by email acknowledgement. ApplicationNumber={ApplicationNumber} Method={Method}",
                application.ApplicationNumber, decision.Method);
        }
    }

    private static bool Matches(TrainingApplication application, SponsorshipAcknowledgementEmail email)
    {
        var reference = application.SponsorshipReference ?? "";
        return reference.Length > 0 &&
               (email.Subject.Contains(reference, StringComparison.OrdinalIgnoreCase) ||
                email.Body.Contains(reference, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(email.InReplyTo?.Trim('<', '>'),
                    $"tni-sponsorship-{application.Id:N}@tni-intelligence",
                    StringComparison.OrdinalIgnoreCase));
    }

    private void Enqueue(string recipient, string? cc, string subject, string heading,
        string intro, TrainingApplication application, ApplicationUser owner)
    {
        var baseUrl = configuration["App:PublicBaseUrl"]?.TrimEnd('/');
        var message = new TrainingEmailMessage(
            recipient, subject, heading, intro,
            [
                $"Application ID: {application.ApplicationNumber}",
                $"Employee: {owner.FullName} ({application.EmployeeId})",
                $"Certification: {application.CertificationName}",
                $"Sponsorship reference: {application.SponsorshipReference}",
                $"Status: {application.Status}",
                $"Active until: {application.SponsorshipExpiresAt:dd/MM/yyyy}"
            ],
            string.IsNullOrWhiteSpace(baseUrl) ? null : $"{baseUrl}/training-applications/{application.Id:D}",
            application.ApplicationNumber, cc, null, null, null, Guid.NewGuid());
        if (!emailQueue.TryEnqueue(message))
            logger.LogWarning("Sponsorship lifecycle email queue full. ApplicationNumber={ApplicationNumber}",
                application.ApplicationNumber);
    }
}
