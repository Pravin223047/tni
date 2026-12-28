using System.Net;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TNI.Application.Abstractions.Email;
using TNI.Application.Abstractions.Reports;
using TNI.Application.Features.FinalDecisions.Models;
using TNI.Domain.Entities;
using TNI.Infrastructure.Identity;
using TNI.Infrastructure.Persistence.Context;

namespace TNI.Infrastructure.Services.Processing;

/// <summary>
/// Delivers employee-facing final HR decision notifications from TniFinalDecisionJobs.
/// SMTP delivery is at-least-once across a process crash; a stable Message-ID is retained
/// per job so downstream mail systems can deduplicate retries where supported.
/// </summary>
public sealed class TniFinalDecisionWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<TniFinalDecisionDispatchOptions> options,
    ILogger<TniFinalDecisionWorker> logger) : BackgroundService
{
    private readonly TniFinalDecisionDispatchOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            logger.LogInformation("Final decision dispatch worker is disabled.");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await ProcessOneAsync(stoppingToken))
                    await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, _options.PollIntervalSeconds)), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogError(ex, "Final decision dispatch iteration failed.");
                await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, _options.PollIntervalSeconds)), stoppingToken);
            }
        }
    }

    internal async Task<bool> ProcessOneAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TNIIntelligenceDbContext>();
        var now = DateTime.UtcNow;
        var leaseBefore = now.AddMinutes(-Math.Max(1, _options.ProcessingLeaseMinutes));
        var candidate = await db.TniFinalDecisionJobs.AsNoTracking()
            .Where(x => (x.Status == "Pending" && (x.NextAttemptAtUtc == null || x.NextAttemptAtUtc <= now)) ||
                        (x.Status == "Processing" && x.StartedAtUtc < leaseBefore) ||
                        (x.Status == "Failed" && x.CreatedAtUtc < now.AddMinutes(-30)))
            .OrderBy(x => x.CreatedAtUtc)
            .Select(x => x.Id)
            .FirstOrDefaultAsync(ct);
        if (candidate == Guid.Empty) return false;

        var claimed = await db.TniFinalDecisionJobs
            .Where(x => x.Id == candidate &&
                ((x.Status == "Pending" && (x.NextAttemptAtUtc == null || x.NextAttemptAtUtc <= now)) ||
                 (x.Status == "Processing" && x.StartedAtUtc < leaseBefore) ||
                 (x.Status == "Failed" && x.CreatedAtUtc < now.AddMinutes(-30))))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Status, "Processing")
                .SetProperty(x => x.AttemptCount, x => x.AttemptCount + 1)
                .SetProperty(x => x.StartedAtUtc, now)
                .SetProperty(x => x.LastErrorCode, (string?)null), ct);
        if (claimed == 0) return true;

        var job = await db.TniFinalDecisionJobs.SingleAsync(x => x.Id == candidate, ct);
        try
        {
            var details = await (
                from app in db.TniApplications.AsNoTracking()
                join employee in db.Users.AsNoTracking() on app.EmployeeUserId equals employee.Id
                where app.Id == job.ApplicationId
                select new
                {
                    app.ApplicationNumber, app.EmployeeId, app.CertificationName, app.Provider,
                    app.ExamCode, app.Category, app.ExamDate, app.Result, app.Status, app.HrApprovedAmount,
                    app.ApprovedAmount, app.ApprovalReference, app.ApprovalDate, app.OriginalExamFee,
                    app.DiscountAmount, app.TaxAmount, app.ActualAmountPaid, app.ReviewerComments,
                    app.RejectionDisposition, app.ReviewedAt, app.CreatedAt,
                    EmployeeName = employee.FullName, EmployeeEmail = employee.Email
                }).SingleOrDefaultAsync(ct);

            if (details is null || string.IsNullOrWhiteSpace(details.EmployeeEmail))
                throw new InvalidOperationException("FinalDecisionRecipientUnavailable");

            var timeline = await db.TniApplicationWorkflowEvents.AsNoTracking()
                .Where(x => x.ApplicationId == job.ApplicationId)
                .OrderBy(x => x.OccurredAtUtc)
                .Select(x => new { x.EventType, x.FromStatus, x.ToStatus, x.Remarks, x.OccurredAtUtc })
                .ToListAsync(ct);

            var templates = scope.ServiceProvider.GetService<IEmailTemplateRenderer>()
                ?? throw new InvalidOperationException("Email template renderer is not registered.");
            var (subject, heading, summary) = BuildDecision(job.DecisionType, details.Status.ToString(),
                details.HrApprovedAmount, details.ReviewerComments, templates, details.CertificationName);
            var pdfGenerator = scope.ServiceProvider.GetRequiredService<IFinalDecisionPdfGenerator>();
            var pdfData = new FinalDecisionPdfData
            {
                DecisionType = job.DecisionType,
                DecisionStatus = details.Status.ToString(),
                RejectionDisposition = details.RejectionDisposition?.ToString(),
                ApplicationNumber = details.ApplicationNumber,
                EmployeeId = details.EmployeeId,
                EmployeeName = details.EmployeeName ?? "Employee",
                EmployeeEmail = details.EmployeeEmail,
                CertificationName = details.CertificationName,
                Provider = details.Provider,
                ExamCode = details.ExamCode,
                Category = details.Category,
                ExamDate = details.ExamDate,
                Result = details.Result,
                SponsorshipApprovedAmount = details.ApprovedAmount,
                ApprovalReference = details.ApprovalReference,
                ApprovalDate = details.ApprovalDate,
                OriginalExamFee = details.OriginalExamFee,
                DiscountAmount = details.DiscountAmount,
                TaxAmount = details.TaxAmount,
                ActualAmountPaid = details.ActualAmountPaid,
                HrApprovedAmount = details.HrApprovedAmount,
                ReviewerComments = details.ReviewerComments,
                ReviewedAt = details.ReviewedAt,
                ApplicationCreatedAt = details.CreatedAt,
                Timeline = DedupeTimeline(timeline.Select(x => (Label: SafeTimelineLabel(x.EventType, x.ToStatus), x.OccurredAtUtc)))
                    .Select(x => new FinalDecisionTimelineItem(x.Label, null, null, null, x.OccurredAtUtc)).ToArray()
            };
            var pdfBytes = await pdfGenerator.GenerateAsync(pdfData, ct);
            if (pdfBytes.Length == 0 || pdfBytes.Length < 5 ||
                !pdfBytes.AsSpan(0, 5).SequenceEqual("%PDF-"u8))
                throw new InvalidOperationException("FinalDecisionPdfGenerationFailed");
            var pdfHash = Convert.ToHexString(SHA256.HashData(pdfBytes));
            Func<string?, string?> e = WebUtility.HtmlEncode;
            var safeTimeline = DedupeTimeline(timeline.Select(x => (Label: SafeTimelineLabel(x.EventType, x.ToStatus), x.OccurredAtUtc)));
            var timelineHtml = safeTimeline.Count == 0
                ? "<li>Claim submitted and reviewed.</li>"
                : string.Join("", safeTimeline.Select(x =>
                    $"<li><strong>{e(x.Label)}</strong> ({ToIndiaTime(x.OccurredAtUtc):dd MMM yyyy HH:mm} IST)</li>"));
            var amount = templates.Money(details.HrApprovedAmount);
            var decisionDate = details.ReviewedAt is { } reviewedAt ? ToIndiaTime(reviewedAt).ToString("dd MMM yyyy HH:mm 'IST'") : "Pending";
            var claimUrl = templates.PublicUrl($"/applications/{job.ApplicationId}");
            var claimCta = claimUrl is null ? string.Empty : "<p><a href='" + e(claimUrl) + "' style='display:inline-block;background-color:#2563eb !important;color:#ffffff !important;text-decoration:none;font-weight:700;padding:12px 20px;border-radius:12px'>View claim in TNI</a></p>";
            var html = $"""
                <div bgcolor="#ffffff" style="background-color:#ffffff !important;color:#1e293b !important;line-height:1.6;overflow-wrap:anywhere;word-break:break-word">
                    <p>Dear {e(details.EmployeeName)},</p>
                    <h2>{e(heading)}</h2>
                    <p>{e(summary)}</p>
                    <h3>Application details</h3>
                    <table cellpadding="6" cellspacing="0" style="border-collapse:collapse;width:100%;table-layout:fixed;overflow-wrap:anywhere;word-break:break-word">
                      <tr><td style="width:38%">Application ID</td><td><strong>{e(details.ApplicationNumber)}</strong></td></tr>
                      <tr><td>Employee ID</td><td>{e(details.EmployeeId)}</td></tr>
                      <tr><td>Certification</td><td>{e(details.CertificationName)}</td></tr>
                      <tr><td>Provider</td><td>{e(details.Provider)}</td></tr>
                      <tr><td>Exam code</td><td>{e(details.ExamCode)}</td></tr>
                      <tr><td>Exam date</td><td>{details.ExamDate:dd MMM yyyy}</td></tr>
                      <tr><td>Decision status</td><td><strong>{e(details.Status.ToString())}</strong></td></tr>
                      <tr><td>HR-approved reimbursement</td><td><strong>{e(amount)}</strong></td></tr>
                      <tr><td>Actual amount paid</td><td>{templates.Money(details.ActualAmountPaid)}</td></tr>
                      <tr><td>Sponsorship reference number</td><td>{e(details.ApprovalReference)}</td></tr>
                      <tr><td>Sponsorship approved amount</td><td>{templates.Money(details.ApprovedAmount)}</td></tr>
                      <tr><td>Decision date</td><td>{decisionDate}</td></tr>
                    </table>
                    <h3>HR remarks / next action</h3>
                    <p>{(string.IsNullOrWhiteSpace(details.ReviewerComments) ? "No additional remarks were recorded." : e(details.ReviewerComments))}</p>
                    <h3>Application timeline</h3><ol>{timelineHtml}</ol>
                    {claimCta}
                    <p>The final decision PDF is attached to this email.</p>
                    <p>Regards,<br/><strong>Learning &amp; Development Team</strong><br/>YASH Technologies</p>
                </div>
                """;
            html = templates.Wrap(subject, html);
            var plain = $"TNI Intelligence - {heading}\nApplication: {details.ApplicationNumber}\nEmployee: {details.EmployeeName} ({details.EmployeeId})\nCertification: {details.CertificationName}\nStatus: {details.Status}\nHR-approved amount: {amount}\nActual amount paid: {templates.Money(details.ActualAmountPaid)}\nSponsorship reference number: {details.ApprovalReference}\nHR remarks: {details.ReviewerComments ?? "None"}\nFinal decision PDF attached.\n\n{summary}\n\nTimeline:\n" +
                string.Join("\n", safeTimeline.Select(x => $"{ToIndiaTime(x.OccurredAtUtc):dd MMM yyyy HH:mm} IST - {x.Label}"));
            var sender = scope.ServiceProvider.GetRequiredService<IFinalDecisionEmailSender>();
            var safeApplicationNumber = string.Concat(details.ApplicationNumber.Select(character =>
                char.IsLetterOrDigit(character) || character is '-' or '_' ? character : '-'));
            await sender.SendAsync(new FinalDecisionEmailMessage(
                details.EmployeeEmail, subject, html, plain, job.MessageId,
                $"TNI-Claim-Decision-{safeApplicationNumber}.pdf", "application/pdf", pdfBytes, pdfHash), ct);

            job.MarkSent(DateTime.UtcNow);
            db.TniApplicationWorkflowEvents.Add(TniApplicationWorkflowEvent.CreateSystemProcessingEvent(
                job.ApplicationId, "FinalDecisionEmailSent", details.Status.ToString(), details.Status.ToString(),
                job.Id.ToString("N"), $"Decision notification delivered; job {job.Id:N}."));
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Final decision email delivered. JobId={JobId} ApplicationId={ApplicationId} DecisionType={DecisionType} Attempt={Attempt}",
                job.Id, job.ApplicationId, job.DecisionType, job.AttemptCount);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            job.MarkFailed("WorkerCancelled", DateTime.UtcNow, Math.Max(1, _options.MaxAttempts),
                TimeSpan.FromSeconds(Math.Max(1, _options.InitialRetryDelaySeconds)));
            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }
        catch (Exception ex)
        {
            var delay = Math.Min(Math.Max(1, _options.MaxRetryDelaySeconds),
                Math.Max(1, _options.InitialRetryDelaySeconds) * Math.Pow(2, Math.Max(0, job.AttemptCount - 1)));
            var code = ex.Message.Contains("RecipientUnavailable", StringComparison.Ordinal)
                ? "FinalDecisionRecipientUnavailable" : "FinalDecisionEmailDeliveryFailed";
            job.MarkFailed(code, DateTime.UtcNow, Math.Max(1, _options.MaxAttempts), TimeSpan.FromSeconds(delay));
            db.TniApplicationWorkflowEvents.Add(TniApplicationWorkflowEvent.CreateSystemProcessingEvent(
                job.ApplicationId, "FinalDecisionEmailFailed", "Processing", job.Status,
                job.Id.ToString("N"), code));
            await db.SaveChangesAsync(ct);
            logger.LogError(ex, "Final decision email failed. JobId={JobId} ApplicationId={ApplicationId} ErrorCode={ErrorCode} Attempt={Attempt}",
                job.Id, job.ApplicationId, code, job.AttemptCount);
        }
        return true;
    }

    private static List<(string Label, DateTime OccurredAtUtc)> DedupeTimeline(
        IEnumerable<(string? Label, DateTime OccurredAtUtc)> items)
    {
        var result = new List<(string, DateTime)>();
        foreach (var item in items.Where(x => x.Label is not null).OrderBy(x => x.OccurredAtUtc))
        {
            // Collapse repeated system events (e.g. DocumentReviewRequired every retry).
            if (result.Count > 0 && result[^1].Item1 == item.Label) continue;
            if (result.Any(x => x.Item1 == item.Label &&
                item.Label is "Claim submitted" or "Claim approved by HR" or "Claim rejected by HR")) continue;
            result.Add((item.Label!, item.OccurredAtUtc));
        }
        return result;
    }

    private static DateTime ToIndiaTime(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc),
            TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"));

    private static string? SafeTimelineLabel(string eventType, string? toStatus) => eventType switch
    {
        "ApplicationSubmitted" or "Submitted" => "Claim submitted",
        "DocumentReviewRequired" => "Documents sent for HR review",
        "AssessmentCompleted" => "Assessment completed",
        "InformationRequested" => "HR requested additional information",
        "ApplicationResubmitted" or "Resubmitted" => "Claim resubmitted",
        "Approved" or "ClaimApproved" => "Claim approved by HR",
        "Rejected" or "ClaimRejected" => "Claim rejected by HR",
        _ when toStatus is "Approved" => "Claim approved by HR",
        _ when toStatus is "Rejected" => "Claim rejected by HR",
        _ when toStatus is "InformationRequested" => "HR requested additional information",
        _ when toStatus is "UnderReview" => "Claim under HR review",
        _ => null
    };

    private static (string Subject, string Heading, string Summary) BuildDecision(
        string decisionType, string status, decimal? amount, string? remarks, IEmailTemplateRenderer templates, string? certificationName = null) =>
        decisionType switch
        {
            "Approve" => ($"Claim approved — {certificationName}", "Your reimbursement claim has been approved.",
                $"HR has approved your reimbursement claim. The approved reimbursement amount is {templates.Money(amount)}."),
            "Reject" => ($"Claim rejected — {certificationName}", "Your reimbursement claim was rejected.",
                "HR has completed its review and recorded a rejection decision. Review the remarks and contact the Learning & Development team if clarification is required."),
            "RequestInformation" => ($"Additional information required — {certificationName}", "Additional information is required.",
                "HR requires additional information before the claim can proceed. Please review the message below and resubmit the requested information through TNI Intelligence."),
            _ => throw new InvalidOperationException("Unsupported final decision job type.")
        };
}
