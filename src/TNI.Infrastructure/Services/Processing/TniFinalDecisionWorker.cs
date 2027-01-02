using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Configuration;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TNI.Application.Abstractions.Email;
using TNI.Application.Abstractions.Reports;
using TNI.Application.Abstractions.Signatures;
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
                    app.DiscountAmount, app.TaxAmount, app.ActualAmountPaid, app.PaymentNotes, app.ReviewerComments,
                    app.RejectionDisposition, app.ReviewedAt, app.CreatedAt,
                    EmployeeName = employee.FullName, EmployeeEmail = employee.Email
                }).SingleOrDefaultAsync(ct);

            if (details is null || string.IsNullOrWhiteSpace(details.EmployeeEmail))
                throw new InvalidOperationException("FinalDecisionRecipientUnavailable");
            var expectedStatus = job.DecisionType switch
            {
                "Approve" => "Approved",
                "Reject" => "Rejected",
                "RequestInformation" => "InformationRequested",
                _ => null
            };
            if (expectedStatus is null || !string.Equals(details.Status.ToString(), expectedStatus, StringComparison.OrdinalIgnoreCase))
            {
                job.MarkSent(DateTime.UtcNow);
                await db.SaveChangesAsync(ct);
                logger.LogInformation("Superseded final decision mail skipped. JobId={JobId} ApplicationId={ApplicationId} DecisionType={DecisionType} CurrentStatus={CurrentStatus}",
                    job.Id, job.ApplicationId, job.DecisionType, details.Status);
                return true;
            }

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
            var signatureProvider = scope.ServiceProvider.GetService<IApprovalSignatureProvider>();
            var signatureBytes = job.DecisionType == "Approve" && signatureProvider is not null
                ? await signatureProvider.GetApprovalSignatureAsync(ct) : null;
            var pdfData = new FinalDecisionPdfData
            {
                DecisionType = job.DecisionType,
                DecisionStatus = HumanStatus(details.Status.ToString()),
                RejectionDisposition = details.RejectionDisposition?.ToString() == "Closed" ? "Closed" : details.RejectionDisposition?.ToString() == "Resubmittable" ? "Resubmittable" : null,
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
                SignatureBytes = signatureBytes,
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
                      <tr><td>Decision status</td><td><strong>{e(HumanStatus(details.Status.ToString()))}</strong></td></tr>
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
            var plain = $"TNI Intelligence - {heading}\nApplication: {details.ApplicationNumber}\nEmployee: {details.EmployeeName} ({details.EmployeeId})\nCertification: {details.CertificationName}\nStatus: {HumanStatus(details.Status.ToString())}\nHR-approved amount: {amount}\nActual amount paid: {templates.Money(details.ActualAmountPaid)}\nSponsorship reference number: {details.ApprovalReference}\nHR remarks: {details.ReviewerComments ?? "None"}\nFinal decision PDF attached.\n\n{summary}\n\nTimeline:\n" +
                string.Join("\n", safeTimeline.Select(x => $"{ToIndiaTime(x.OccurredAtUtc):dd MMM yyyy HH:mm} IST - {x.Label}"));
            var sender = scope.ServiceProvider.GetRequiredService<IFinalDecisionEmailSender>();
            var safeApplicationNumber = string.Concat(details.ApplicationNumber.Select(character =>
                char.IsLetterOrDigit(character) || character is '-' or '_' ? character : '-'));
            // HR copy designed to forward directly to Finance only for approved reimbursement.
            if (job.DecisionType == "Approve")
            {
            var configuration = scope.ServiceProvider.GetService<IConfiguration>();
            var configuredHr = configuration?["ReportEmail:HrEmail"]?.Trim();
            string? hrEmail = MailAddress.TryCreate(configuredHr, out var parsedHr) &&
                !string.Equals(parsedHr.Address, details.EmployeeEmail, StringComparison.OrdinalIgnoreCase)
                ? parsedHr.Address : null;
            if (hrEmail is null)
            {
                var provider = scope.ServiceProvider.GetService<IReportEmailRecipientProvider>();
                if (provider is not null)
                {
                    var authorized = await provider.GetAuthorizedHrRecipientsAsync(ct);
                    hrEmail = authorized.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x.Email) &&
                        !string.Equals(x.Email.Trim(), details.EmployeeEmail, StringComparison.OrdinalIgnoreCase))?.Email?.Trim();
                }
            }
            if (string.IsNullOrWhiteSpace(hrEmail))
                throw new InvalidOperationException("FinalDecisionHrRecipientUnavailable");
            await sender.SendAsync(new FinalDecisionEmailMessage(
                details.EmployeeEmail, subject, html, plain, job.MessageId,
                $"TNI-Claim-Decision-{safeApplicationNumber}.pdf", "application/pdf", pdfBytes, pdfHash), ct);

            var financeSubject = $"For Finance — Reimbursement {HumanStatus(details.Status.ToString())} — {details.CertificationName} ({details.ExamCode}) — {amount}";
            var paymentSummary = string.IsNullOrWhiteSpace(details.PaymentNotes)
                ? "Bank statement and payment receipt verified in TNI; use employee payroll bank details on record. No full bank account number is included in this email."
                : details.PaymentNotes;
            var hrHtml = $"""
                <div bgcolor="#ffffff" style="background-color:#ffffff !important;color:#1e293b !important;line-height:1.6;overflow-wrap:anywhere;word-break:break-word">
                    <p>Dear HR Reviewer,</p>
                    <h2>Final claim decision — forward to Finance for reimbursement</h2>
                    <p><strong>Action for HR:</strong> Please forward this email with the attached final decision PDF to the Finance team for actual reimbursement processing.</p>
                    <p><strong>Suggested Finance subject:</strong> {e(financeSubject)}</p>
                    <table cellpadding="6" cellspacing="0" style="border-collapse:collapse;width:100%;table-layout:fixed;overflow-wrap:anywhere;word-break:break-word">
                      <tr><td style="width:38%">Employee</td><td><strong>{e(details.EmployeeName)}</strong></td></tr>
                      <tr><td>Employee ID</td><td>{e(details.EmployeeId)}</td></tr>
                      <tr><td>Employee email</td><td>{e(details.EmployeeEmail)}</td></tr>
                      <tr><td>Application ID</td><td>{e(details.ApplicationNumber)}</td></tr>
                      <tr><td>Certification</td><td>{e(details.CertificationName)} ({e(details.ExamCode)})</td></tr>
                      <tr><td>Provider</td><td>{e(details.Provider)}</td></tr>
                      <tr><td>Sponsorship reference number</td><td>{e(details.ApprovalReference)}</td></tr>
                      <tr><td>Sponsorship approved amount</td><td>{templates.Money(details.ApprovedAmount)}</td></tr>
                      <tr><td>Actual amount paid</td><td>{templates.Money(details.ActualAmountPaid)}</td></tr>
                      <tr><td>HR-approved payable amount</td><td><strong>{e(amount)}</strong></td></tr>
                      <tr><td>Decision</td><td><strong>{e(HumanStatus(details.Status.ToString()))}</strong> on {decisionDate}</td></tr>
                      <tr><td>Payment / bank summary</td><td>{e(paymentSummary)}</td></tr>
                      <tr><td>HR remarks</td><td>{e(details.ReviewerComments ?? "None")}</td></tr>
                    </table>
                    {claimCta}
                    <p>The final decision PDF is attached. Finance should pay only the HR-approved payable amount above after verifying employee payroll bank details in the finance system.</p>
                    <p>Regards,<br/><strong>Learning &amp; Development Team</strong><br/>YASH Technologies</p>
                </div>
                """;
            hrHtml = templates.Wrap(financeSubject, hrHtml, "Confidential HR / Finance communication");
            var hrPlain = $"For Finance - Reimbursement {HumanStatus(details.Status.ToString())} - {details.CertificationName} ({details.ExamCode}) - {amount}\n\nHR action: Forward this email with attached PDF to Finance for actual reimbursement.\nEmployee: {details.EmployeeName} ({details.EmployeeId})\nEmployee email: {details.EmployeeEmail}\nApplication ID: {details.ApplicationNumber}\nCertification: {details.CertificationName} ({details.ExamCode})\nProvider: {details.Provider}\nSponsorship reference: {details.ApprovalReference}\nSponsorship approved: {templates.Money(details.ApprovedAmount)}\nActual paid: {templates.Money(details.ActualAmountPaid)}\nHR-approved payable: {amount}\nDecision: {HumanStatus(details.Status.ToString())} on {decisionDate}\nPayment/bank summary: {paymentSummary}\nHR remarks: {details.ReviewerComments ?? "None"}\nFinal decision PDF attached.";
            await sender.SendAsync(new FinalDecisionEmailMessage(
                hrEmail, financeSubject, hrHtml, hrPlain, job.MessageId.Replace("@", "-hr-finance@"),
                $"TNI-Claim-Decision-{safeApplicationNumber}.pdf", "application/pdf", pdfBytes, pdfHash), ct);
            }

            job.MarkSent(DateTime.UtcNow);
            db.TniApplicationWorkflowEvents.Add(TniApplicationWorkflowEvent.CreateSystemProcessingEvent(
                job.ApplicationId, "FinalDecisionEmailSent", details.Status.ToString(), details.Status.ToString(),
                job.Id.ToString("N"), job.DecisionType == "Approve"
                    ? "Employee final mail and HR Finance-forwardable mail sent."
                    : "Employee final decision mail sent."));
            if (job.DecisionType == "Approve")
                db.TniApplicationWorkflowEvents.Add(TniApplicationWorkflowEvent.CreateSystemProcessingEvent(
                    job.ApplicationId, "FinanceMailSent", details.Status.ToString(), details.Status.ToString(),
                    job.Id.ToString("N"), "HR Finance-forwardable mail sent with final decision PDF."));
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Final decision and HR Finance mail delivered. JobId={JobId} ApplicationId={ApplicationId} DecisionType={DecisionType} Attempt={Attempt}",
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
                job.ApplicationId, "FinalDecisionEmailFailed", "Submitted", "Submitted", job.Id.ToString("N"),
                "Final decision email needs another attempt and will retry automatically."));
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

    private static string HumanStatus(string status) => status switch
    {
        "Approved" => "Approved — Closed",
        "Rejected" => "Rejected — Closed",
        "InformationRequested" => "Information Requested",
        "DocumentReviewRequired" => "Document Review Required",
        "UnderReview" => "Under Review",
        _ => status
    };

    private static string? SafeTimelineLabel(string eventType, string? toStatus) => eventType switch
    {
        "ApplicationSubmitted" or "Submitted" or "ClaimSubmitted" => "Claim submitted",
        "ProcessingStarted" => "Document processing started",
        "DocumentReviewRequired" => "HR verification required",
        "HrVerificationEmailSent" => "HR verification required — Mail Sent",
        "HrVerificationEmailFailed" => "HR verification email retrying",
        "HrDocumentManualReview" => "HR document manually reviewed",
        "DocumentReplacementActivated" => "Latest document version activated",
        "AssessmentCompleted" => "Assessment completed",
        "UnderReview" => "Claim under HR review",
        "ReportGenerated" => "PDF reports generated",
        "MailSent" => "Mail Sent",
        "Approve" or "Approved" or "ClaimApproved" => "Claim approved by HR",
        "Reject" or "Rejected" or "ClaimRejected" => "Claim rejected by HR",
        "RequestInformation" or "InformationRequested" => "HR requested additional information",
        "ApplicationResubmitted" or "Resubmitted" => "Claim resubmitted",
        "EmployeeComment" => "Employee comment added",
        "AssessmentFindingOverridden" => "Assessment finding overridden",
        "HrDocumentReplacementUnlocked" => "Document replacement unlocked",
        "FinalDecisionEmailSent" => "Final decision — Mail Sent",
        "FinanceMailSent" => "Finance mail — Mail Sent",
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
