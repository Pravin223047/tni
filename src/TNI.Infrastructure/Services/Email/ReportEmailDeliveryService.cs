using System.Security.Cryptography;
using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using TNI.Application.Abstractions.Email;
using TNI.Application.Abstractions.Persistence;
using TNI.Application.Abstractions.Storage;
using TNI.Domain.Enums;
using TNI.Infrastructure.Persistence.Context;
using TNI.Application.Abstractions.Reports;

namespace TNI.Infrastructure.Services.Email;

public sealed class ReportEmailDeliveryService(
    TNIIntelligenceDbContext db,
    ITniReportEmailDeliveryRepository deliveries,
    IReportEmailRecipientProvider recipients,
    IReportEmailSender sender,
    IDocumentStorageService storage,
    IConfiguration configuration,
    ILogger<ReportEmailDeliveryService> logger,
    IApplicationReportDataProvider reportDataProvider) : IReportEmailDeliveryService
{
    private readonly IApplicationReportDataProvider _reportDataProvider = reportDataProvider;
    private const long DefaultMaxAttachmentBytes = 15 * 1024 * 1024;

    public async Task SendReportsAsync(Guid assessmentId, CancellationToken ct = default)
    {
        if (assessmentId == Guid.Empty) throw new ArgumentException("Assessment ID is required.", nameof(assessmentId));

        var reports = await db.TniApplicationReports.AsNoTracking()
            .Where(x => x.AssessmentId == assessmentId)
            .ToListAsync(ct);

        var employeeReport = reports.SingleOrDefault(x => x.ReportType == TniReportType.Employee);
        var hrReport = reports.SingleOrDefault(x => x.ReportType == TniReportType.HR);


        var failures = new List<string>();

        // Resolve and create both audiences independently before sending either.
        ReportEmailRecipient? employeeRecipient = null;

        if (employeeReport is not null)
        {
            try
            {
                employeeRecipient = await recipients.GetEmployeeRecipientAsync(employeeReport.ApplicationId, ct);
                await deliveries.GetOrCreateAsync(employeeReport.Id, employeeRecipient.UserId, employeeRecipient.Email ?? string.Empty, employeeReport.ReportType, ct);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Could not resolve employee report recipient. AssessmentId={AssessmentId} ErrorCode=RecipientUnavailable", assessmentId);
                failures.Add("RecipientUnavailable");
            }
        }

        string? hrEmail = null;
        Guid? hrUserId = null;
        if (hrReport is not null)
        {
            try
            {
                var configuredHrEmail = configuration["ReportEmail:HrEmail"]?.Trim();
                if (MailAddress.TryCreate(configuredHrEmail, out var parsedHrEmail))
                {
                    hrEmail = parsedHrEmail.Address;
                    if (employeeRecipient?.Email is { Length: > 0 } employeeEmail &&
                        string.Equals(
                            employeeEmail.Trim(),
                            hrEmail,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        hrEmail = null;
                    }
                }

                if (string.IsNullOrWhiteSpace(hrEmail))
                {
                    failures.Add("HrRecipientUnavailable");
                    logger.LogWarning(
                        "Configured HR report recipient is missing, invalid or matches the employee recipient. AssessmentId={AssessmentId} ErrorCode=HrRecipientUnavailable",
                        assessmentId);
                }
                else
                {
                    // Link the independently configured HR mailbox to Identity only when a matching user exists.
                    var normalizedHrEmail = hrEmail.ToUpperInvariant();
                    hrUserId = await db.Users.AsNoTracking()
                        .Where(x => x.NormalizedEmail == normalizedHrEmail)
                        .Select(x => (Guid?)x.Id)
                        .SingleOrDefaultAsync(ct);
                    await deliveries.GetOrCreateAsync(
                        hrReport.Id,
                        hrUserId,
                        hrEmail,
                        hrReport.ReportType,
                        ct);
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Could not resolve configured HR email recipient. AssessmentId={AssessmentId} ErrorCode=HrRecipientUnavailable", assessmentId);
                failures.Add("HrRecipientUnavailable");
            }
        }

        // A recipient's failure must not prevent the other audience from being attempted.
        if (employeeReport is not null && employeeRecipient is not null)
        {
            if (!employeeRecipient.IsEligible || string.IsNullOrWhiteSpace(employeeRecipient.Email))
            {
                failures.Add("RecipientUnavailable");
                if (!string.IsNullOrWhiteSpace(employeeRecipient.Email))
                {
                    try { await DeliverAsync(employeeReport, employeeRecipient.UserId, employeeRecipient.Email, false, ct); }
                    catch (Exception ex) { failures.Add(Classify(ex)); }
                }
            }
            else
            {
                try { await DeliverAsync(employeeReport, employeeRecipient.UserId, employeeRecipient.Email, true, ct); }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Employee report delivery failed independently. AssessmentId={AssessmentId} ErrorCode={ErrorCode}",
                        assessmentId, Classify(ex));
                    failures.Add(Classify(ex));
                }
            }
        }

        if (hrReport is not null && !string.IsNullOrWhiteSpace(hrEmail))
        {
            try
            {
                await DeliverAsync(hrReport, hrUserId, hrEmail, true, ct);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "HR report delivery failed independently. AssessmentId={AssessmentId} ErrorCode={ErrorCode}",
                    assessmentId, Classify(ex));
                failures.Add(Classify(ex));
            }
        }

        if (failures.Count > 0)
            throw new InvalidOperationException(string.Join("|", failures.Distinct()));

    }

    private async Task DeliverAsync(
        TNI.Domain.Entities.TniApplicationReport report,
        Guid? recipientUserId,
        string recipientEmail,
        bool recipientEligible,
        CancellationToken ct)
    {
        var row = await deliveries.GetOrCreateAsync(
            report.Id, recipientUserId, recipientEmail, report.ReportType, ct);

        if (row.Status == TniReportEmailDeliveryStatus.Sent)
        {
            logger.LogInformation("Report email already sent. ReportId={ReportId} RecipientUserId={RecipientUserId} ReportType={ReportType}",
                report.Id, recipientUserId, report.ReportType);
            return;
        }

        if (!recipientEligible || string.IsNullOrWhiteSpace(recipientEmail))
        {
            if (await deliveries.TryClaimAsync(row.Id, ct))
                await deliveries.MarkFailedAsync(row.Id, "RecipientUnavailable", ct);
            logger.LogWarning("Report email recipient unavailable. ReportId={ReportId} RecipientUserId={RecipientUserId} ReportType={ReportType}",
                report.Id, recipientUserId, report.ReportType);
            throw new InvalidOperationException("RecipientUnavailable");
        }

        if (!await deliveries.TryClaimAsync(row.Id, ct))
            return;

        try
        {
            byte[] bytes;
            try
            {
                await using var stream = await storage.OpenReadAsync(report.StorageKey, ct);
                using var memory = new MemoryStream();
                await stream.CopyToAsync(memory, ct);
                bytes = memory.ToArray();
            }
            catch (IOException ex)
            {
                throw new InvalidOperationException("AttachmentStorageFailed", ex);
            }

            var maxBytes = configuration.GetValue<long>(
                "ReportEmail:MaxAttachmentBytes", DefaultMaxAttachmentBytes);
            if (bytes.Length == 0 || bytes.LongLength > maxBytes)
                throw new InvalidOperationException("ReportAttachmentInvalid");

            var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            if (bytes.LongLength != report.FileSizeBytes ||
                !string.Equals(hash, report.Sha256Hash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("ReportAttachmentIntegrityFailed");

            var audience = report.ReportType == TniReportType.Employee ? "employee" : "hr";
            var (subject, htmlBody, plainBody) = report.ReportType == TniReportType.Employee
                ? await BuildEmployeeEmailAsync(report.AssessmentId, ct)
                : BuildHrEmail(report.AssessmentId);
            await sender.SendReportAsync(new ReportEmailMessage(
                recipientEmail, subject, htmlBody, $"tni-report-{audience}.pdf",
                "application/pdf", bytes, hash, row.MessageId, report.ReportType, plainBody), ct);

            await deliveries.MarkSentAsync(row.Id, ct);
            logger.LogInformation("Report email sent. ReportId={ReportId} RecipientUserId={RecipientUserId} RecipientEmail={RecipientEmail} ReportType={ReportType} Sha256={Sha256}",
                report.Id, recipientUserId, recipientEmail, report.ReportType, hash);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            await SafeMarkFailedAsync(row.Id, "Cancelled");
            throw;
        }
        catch (Exception ex)
        {
            var code = Classify(ex);
            await SafeMarkFailedAsync(row.Id, code);
            logger.LogError(ex, "Report email delivery failed. ReportId={ReportId} RecipientUserId={RecipientUserId} RecipientEmail={RecipientEmail} ReportType={ReportType} ErrorCode={ErrorCode}",
                report.Id, recipientUserId, recipientEmail, report.ReportType, code);
            throw;
        }
    }


    private async Task<(string Subject, string Html, string Plain)> BuildEmployeeEmailAsync(
        Guid assessmentId, CancellationToken ct)
    {
        var provider = _reportDataProvider;
        var data = await provider.GetEmployeeReportDataAsync(assessmentId, ct);
        var a = data.Application;
        var subject = $"{data.Outcome} - Application Review | {a.ApplicationNumber}";
        var findings = data.Findings.Count == 0
            ? "<li>No employee-facing findings were recorded.</li>"
            : string.Join("", data.Findings.Select(f =>
                $"<li><strong>{System.Net.WebUtility.HtmlEncode(f.Category)}</strong>: {System.Net.WebUtility.HtmlEncode(f.Message)}</li>"));
        string paragraph = data.Outcome switch
        {
            "Passed" => $"The information and supporting documents submitted with your application have met the evaluated assessment criteria. Your application details have been forwarded to the Learning &amp; Development team for the next stage of verification. Once the team completes its confirmation, you will receive a separate email notification. You may then submit your reimbursement claim in accordance with the applicable company process. Approved amount: {Money(a.ApprovedAmount)}. Actual amount paid recorded: {Money(a.ActualAmountPaid)}.",
            "Failed" => "The review identified one or more items that do not currently meet the required assessment criteria. Please refer to the findings below for the reason(s), including any missing or inconsistent information. Update the application details and upload the corrected or missing supporting documents within 2 days of receiving this communication. The application can be reviewed again after the required updates have been submitted.",
            _ => "The initial assessment requires additional review by the Learning & Development team. This status is not a final approval or rejection. The team will review the outstanding points and contact you if clarification or further documents are required. Please wait for the team's confirmation before proceeding with a reimbursement claim."
        };
        var html = $@"<div style=""margin:0;padding:24px;background:#f3f6fa;font-family:Arial,sans-serif;color:#263445"">
<div style=""max-width:680px;margin:auto;background:#fff;border:1px solid #dce4ee"">
<div style=""padding:18px 24px;border-bottom:4px solid #1765a8"">
<table role=""presentation"" cellpadding=""0"" cellspacing=""0"" border=""0"" width=""100%"" style=""border-collapse:collapse""><tr>
<td width=""25%"" style=""width:25%"">&nbsp;</td>
<td width=""50%"" align=""center"" style=""width:50%;text-align:center"">
<h1 style=""font-size:22px;color:#174f83;margin:0 0 3px"">TNI Intelligence</h1>
<div style=""font-size:13px;color:#68788a"">Learning &amp; Development</div></td>
<td width=""25%"" align=""right"" valign=""middle"" style=""width:25%;text-align:right"">
<img src=""cid:yash-logo"" alt=""YASH Technologies"" width=""132"" style=""display:block;width:132px;max-width:100%;height:auto;margin-left:auto"" /></td>
</tr></table></div>
<div style=""padding:28px 32px;line-height:1.65;font-size:14px"">
<p><strong>{System.Net.WebUtility.HtmlEncode(a.EmployeeName)}</strong><br/>Employee ID: {System.Net.WebUtility.HtmlEncode(a.EmployeeId)}<br/>{System.Net.WebUtility.HtmlEncode(a.ApplicationNumber)}<br/>Date of Issue: {a.AssessedAt.ToLocalTime():dd/MM/yyyy}<br/>YASH Technologies Private Limited</p>
<p><strong>Subject: {System.Net.WebUtility.HtmlEncode(subject)}</strong></p>
<p>Dear {System.Net.WebUtility.HtmlEncode(a.EmployeeName)},</p>
<p>We are writing to provide an update on the review of your application for {System.Net.WebUtility.HtmlEncode(a.CertificationName)}. The Learning &amp; Development team has reviewed the information and supporting documents submitted with your application. The assessment outcome and observations are provided below for your reference.</p>
<p style=""background:#eef4fa;padding:14px;border-left:4px solid #1765a8""><strong>Assessment status: {data.Outcome}</strong><br/>Documents reviewed: {data.DocumentsAnalyzed} | Documents requiring submission: {data.DocumentsMissing}</p>
<p>{paragraph}</p><p><strong>Assessment findings</strong></p><ul>{findings}</ul>
<p>{(data.DocumentsMissing > 0 ? "Please update the application and provide missing information within 2 days." : "Please retain this communication for your records.")}</p>
<p>Thanking you,<br/><strong>Learning &amp; Development Team</strong><br/><strong>YASH Technologies</strong></p>
<p style=""font-size:11px;color:#718096;border-top:1px solid #e5eaf0;padding-top:12px"">This assessment communication is based on the information available at the time of review. It does not replace the organization's final reimbursement authorization.</p>
</div></div></div>";
        var plain = $"TNI Intelligence - Learning & Development\n{subject}\n\nDear {a.EmployeeName},\n\nWe are writing to provide an update on your {a.CertificationName} application. Outcome: {data.Outcome}.\n\n{System.Net.WebUtility.HtmlDecode(paragraph)}\n\nAssessment findings:\n{string.Join("\n", data.Findings.Select(f => $"{f.Category}: {f.Message}"))}\n\nThanking you,\nLearning & Development Team\nYASH Technologies";
        return (subject, html, plain);
    }

    private (string Subject, string Html, string Plain) BuildHrEmail(Guid assessmentId)
    {
        var subject = $"Internal Application Review — HR Action Required | {assessmentId:N}";
        var html = $@"<div style=""font-family:Arial,sans-serif;max-width:680px;margin:auto;color:#263445;line-height:1.6"">
<div style=""border-bottom:4px solid #1765a8;padding:18px 20px""><table role=""presentation"" cellpadding=""0"" cellspacing=""0"" border=""0"" width=""100%""><tr><td width=""25%"">&nbsp;</td><td width=""50%"" align=""center""><h2 style=""margin:0;color:#174f83"">TNI Intelligence</h2><div>Learning &amp; Development</div><div style=""font-size:11px;color:#8a3440"">Confidential HR Communication</div></td><td width=""25%"" align=""right"" valign=""middle""><img src=""cid:yash-logo"" alt=""YASH Technologies"" width=""132"" style=""display:block;width:132px;max-width:100%;height:auto;margin-left:auto""/></td></tr></table></div>
<p><strong>Subject: {subject}</strong></p><p>Dear Authorized HR Reviewer,</p>
<p>The attached internal assessment report contains the persisted assessment snapshot, detailed findings, policy-rule observations, and the HR review section for the associated application. Please review the evidence and applicable policy before recording an organizational decision.</p>
<p><strong>Important:</strong> The AI-generated assessment is advisory only. It is not an approval or rejection. The final organizational decision must be made by an authorized HR reviewer.</p>
<p>Thanking you,<br/><strong>Learning &amp; Development Team</strong><br/><strong>YASH Technologies</strong></p>
<p style=""font-size:11px;color:#a33"">Confidential — for authorized HR recipients only.</p></div>";
        var plain = $"TNI Intelligence - Confidential HR Communication\n{subject}\n\nDear Authorized HR Reviewer,\n\nThe attached internal assessment report contains detailed findings, policy observations and the HR decision section. Review the evidence and applicable policy before recording a decision.\n\nThe AI-generated assessment is advisory only. It is not an approval or rejection. The final organizational decision must be made by an authorized HR reviewer.\n\nLearning & Development Team\nYASH Technologies";
        return (subject, html, plain);
    }

    private static string Money(decimal? value) => value.HasValue ? $"INR {value.Value:N2}" : "not available";

    private async Task SafeMarkFailedAsync(Guid id, string code)
    {
        try { await deliveries.MarkFailedAsync(id, code, CancellationToken.None); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not persist email delivery failure. DeliveryId={DeliveryId} ErrorCode={ErrorCode}", id, code);
        }
    }

    private static string Classify(Exception ex) => ex switch
    {
        OperationCanceledException => "Cancelled",
        _ when ex.Message.Contains("Missing email setting", StringComparison.OrdinalIgnoreCase) ||
               ex.Message.Contains("SmtpPort is invalid", StringComparison.OrdinalIgnoreCase) => "SmtpConfigurationMissing",
        _ when ex.Message == "SmtpAuthenticationFailed" => "SmtpAuthenticationFailed",
        _ when ex.Message == "AttachmentStorageFailed" => "AttachmentStorageFailed",
        MailKit.Security.AuthenticationException => "SmtpAuthenticationFailed",
        MailKit.Net.Smtp.SmtpCommandException smtp when smtp.StatusCode is MailKit.Net.Smtp.SmtpStatusCode.AuthenticationRequired or MailKit.Net.Smtp.SmtpStatusCode.AuthenticationMechanismTooWeak => "SmtpAuthenticationFailed",
        _ when ex.Message == "ReportAttachmentInvalid" => "AttachmentInvalid",
        _ when ex.Message == "ReportAttachmentIntegrityFailed" => "AttachmentIntegrityFailed",
        _ when ex.Message.Contains("NoAuthorizedHrRecipientsConfigured", StringComparison.Ordinal) => "HrRecipientUnavailable",
        _ => "SmtpOrDeliveryFailed"
    };
}
