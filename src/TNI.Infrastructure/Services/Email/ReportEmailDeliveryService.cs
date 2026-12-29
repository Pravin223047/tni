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
    IApplicationReportDataProvider reportDataProvider,
    IEmailTemplateRenderer? templates = null) : IReportEmailDeliveryService
{
    private readonly IApplicationReportDataProvider _reportDataProvider = reportDataProvider;
    private readonly IEmailTemplateRenderer _templates = templates ?? new EmailTemplateRenderer(configuration);
    private const long DefaultMaxAttachmentBytes = 15 * 1024 * 1024;

    public async Task SendReportsAsync(Guid assessmentId, CancellationToken ct = default)
    {
        if (assessmentId == Guid.Empty) throw new ArgumentException("Assessment ID is required.", nameof(assessmentId));

        logger.LogInformation("Claim report mail delivery starting. AssessmentId={AssessmentId}", assessmentId);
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
                    // Fallback: first authorized HRReviewer (never the employee) when
                    // ReportEmail:HrEmail is not configured in Azure App Configuration.
                    var authorized = await recipients.GetAuthorizedHrRecipientsAsync(ct);
                    var fallback = authorized.FirstOrDefault(x =>
                        !string.IsNullOrWhiteSpace(x.Email) &&
                        !string.Equals(x.Email.Trim(), employeeRecipient?.Email?.Trim(), StringComparison.OrdinalIgnoreCase));
                    if (fallback is not null) { hrEmail = fallback.Email!.Trim(); hrUserId = fallback.UserId; }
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
                    hrUserId ??= await db.Users.AsNoTracking()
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
        {
            logger.LogError(
                "Claim report mail delivery incomplete. AssessmentId={AssessmentId} ErrorCodes={ErrorCodes}",
                assessmentId, string.Join("|", failures.Distinct()));
            throw new InvalidOperationException(string.Join("|", failures.Distinct()));
        }
        logger.LogInformation("Claim report mail delivery completed. AssessmentId={AssessmentId} MailStatus={MailStatus}",
            assessmentId, "Mail Sent");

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
        {
            logger.LogWarning(
                "Claim report mail delivery was not claimed; another worker may own it or it is already sent. DeliveryId={DeliveryId} ReportId={ReportId} ReportType={ReportType} Status={Status}",
                row.Id, report.Id, report.ReportType, row.Status);
            return;
        }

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
            if (bytes.Length < 5 || bytes.LongLength > maxBytes || !bytes.AsSpan(0, 5).SequenceEqual("%PDF-"u8))
                throw new InvalidOperationException("ReportAttachmentInvalid");

            var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            if (bytes.LongLength != report.FileSizeBytes ||
                !string.Equals(hash, report.Sha256Hash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("ReportAttachmentIntegrityFailed");

            var audience = report.ReportType == TniReportType.Employee ? "employee" : "hr";
            var (subject, htmlBody, plainBody) = report.ReportType == TniReportType.Employee
                ? await BuildEmployeeEmailAsync(report.AssessmentId, ct)
                : await BuildHrEmailAsync(report.AssessmentId, ct);
            await sender.SendReportAsync(new ReportEmailMessage(
                recipientEmail, subject, htmlBody, $"tni-report-{audience}.pdf",
                "application/pdf", bytes, hash, row.MessageId, report.ReportType, plainBody), ct);

            await deliveries.MarkSentAsync(row.Id, ct);
            logger.LogInformation("Report email sent. ReportId={ReportId} RecipientUserId={RecipientUserId} RecipientDomain={RecipientDomain} ReportType={ReportType} Sha256={Sha256}",
                report.Id, recipientUserId, RecipientDomain(recipientEmail), report.ReportType, hash);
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
            logger.LogError(ex, "Report email delivery failed. ReportId={ReportId} RecipientUserId={RecipientUserId} RecipientDomain={RecipientDomain} ReportType={ReportType} ErrorCode={ErrorCode}",
                report.Id, recipientUserId, RecipientDomain(recipientEmail), report.ReportType, code);
            throw;
        }
    }


    private async Task<(string Subject, string Html, string Plain)> BuildEmployeeEmailAsync(
        Guid assessmentId, CancellationToken ct)
    {
        var provider = _reportDataProvider;
        var data = await provider.GetEmployeeReportDataAsync(assessmentId, ct);
        var a = data.Application;
        var subject = $"{data.Outcome} - {a.CertificationName} ({a.ExamCode})";
        var findings = data.Findings.Count == 0
            ? "<li>No employee-facing findings were recorded.</li>"
            : string.Join("", data.Findings.Select(f =>
                $"<li><strong>{System.Net.WebUtility.HtmlEncode(f.Category)}</strong>: {System.Net.WebUtility.HtmlEncode(f.Message)}</li>"));
        string paragraph = data.Outcome switch
        {
            "Passed" => $"The information and supporting documents submitted with your application have met the evaluated assessment criteria. Sponsorship approved amount: {_templates.Money(a.ApprovedAmount)}. Actual amount paid recorded: {_templates.Money(a.ActualAmountPaid)}. Your claim is now awaiting the final HR decision.",
            "Failed" => "The review identified one or more items that do not currently meet the required assessment criteria. Please refer to the findings below for the reason(s), including any missing or inconsistent information. Update the application details and upload the corrected or missing supporting documents within 2 days of receiving this communication. The application can be reviewed again after the required updates have been submitted.",
            _ => "The initial assessment requires additional review by the Learning & Development team. This status is not a final approval or rejection. The team will review the outstanding points and contact you if clarification or further documents are required. No action is needed unless HR requests information."
        };
        var sponsorshipReference = a.SponsorshipReferenceNumber ?? "Not available";
        var cta = CtaHtml($"/applications/{a.ApplicationId}", "View claim in TNI");
        var body = $@"<p><strong>{System.Net.WebUtility.HtmlEncode(a.EmployeeName)}</strong><br/>Employee ID: {System.Net.WebUtility.HtmlEncode(a.EmployeeId)}<br/>{System.Net.WebUtility.HtmlEncode(a.CertificationName)} ({System.Net.WebUtility.HtmlEncode(a.ExamCode)})<br/>Date of Issue: {a.AssessedAt.ToLocalTime():dd/MM/yyyy}<br/>YASH Technologies Private Limited</p>
<p><strong>Subject: {System.Net.WebUtility.HtmlEncode(subject)}</strong></p>
<p>Dear {System.Net.WebUtility.HtmlEncode(a.EmployeeName)},</p>
<p>We are writing to provide an update on the review of your application for {System.Net.WebUtility.HtmlEncode(a.CertificationName)}. The Learning &amp; Development team has reviewed the information and supporting documents submitted with your application. The assessment outcome and observations are provided below for your reference.</p>
<p class=""tni-status-card"" bgcolor=""#172554"" style=""color:#ffffff !important;-webkit-text-fill-color:#ffffff;background-color:#172554 !important;padding:16px;border:1px solid #172554;border-left:5px solid #22d3ee;border-radius:16px""><strong>Assessment status: {data.Outcome}</strong><br/>Documents reviewed: {data.DocumentsAnalyzed} | Documents requiring submission: {data.DocumentsMissing}</p>
<p>{paragraph}</p><p><strong>Assessment findings</strong></p><ul>{findings}</ul>
<p>{(data.DocumentsMissing > 0 ? "Please update the application and provide missing information within 2 days." : "Please retain this communication for your records.")}</p>
<p style='overflow-wrap:anywhere'><strong>Application ID:</strong> {System.Net.WebUtility.HtmlEncode(a.ApplicationNumber)}<br/><strong>Certification:</strong> {System.Net.WebUtility.HtmlEncode(a.CertificationName)} ({System.Net.WebUtility.HtmlEncode(a.ExamCode)})<br/><strong>Provider:</strong> {System.Net.WebUtility.HtmlEncode(a.Provider)}<br/><strong>Sponsorship reference number:</strong> {System.Net.WebUtility.HtmlEncode(sponsorshipReference)}<br/><strong>Sponsorship approved amount:</strong> {_templates.Money(a.ApprovedAmount)}<br/><strong>Actual amount paid:</strong> {_templates.Money(a.ActualAmountPaid)}</p>{cta}<p>The assessment PDF is attached to this email.</p><p>Thanking you,<br/><strong>Learning &amp; Development Team</strong><br/><strong>YASH Technologies</strong></p>
<p style=""font-size:11px;color:#718096;border-top:1px solid #e5eaf0;padding-top:12px"">This assessment communication is based on the information available at the time of review. It does not replace the organization's final reimbursement authorization.</p>
";
        var html = _templates.Wrap(subject, body);
        var plain = $"TNI Intelligence - Learning & Development\n{subject}\n\nDear {a.EmployeeName},\n\nWe are writing to provide an update on your {a.CertificationName} application. Outcome: {data.Outcome}.\n\n{System.Net.WebUtility.HtmlDecode(paragraph)}\n\nAssessment findings:\n{string.Join("\n", data.Findings.Select(f => $"{f.Category}: {f.Message}"))}\n\nThanking you,\nLearning & Development Team\nYASH Technologies";
        return (subject, html, plain);
    }

    private async Task<(string Subject, string Html, string Plain)> BuildHrEmailAsync(Guid assessmentId, CancellationToken ct)
    {
        var data = await _reportDataProvider.GetHrReportDataAsync(assessmentId, ct);
        var a = data.Application;
        var outcome = data.RequiresManualReview ? "Manual review required" : data.IsWithinPolicy && data.DocumentsMissing == 0 ? "Assessment passed" : "Assessment findings require review";
        var subject = $"HR action required — {a.CertificationName} ({a.ExamCode}) | {outcome}";
        string E(string? value) => System.Net.WebUtility.HtmlEncode(value ?? "Not available");
        var body = $@"
<p>Dear Authorized HR Reviewer,</p>
<p>A claim assessment is ready for HR review. The detailed HR assessment PDF is attached.</p>
<table role=""presentation"" cellpadding=""6"" cellspacing=""0"" border=""0"" width=""100%"" style=""width:100%;border-collapse:collapse;table-layout:fixed;overflow-wrap:anywhere;word-break:break-word"">
<tr><td style=""width:38%""><strong>Application ID</strong></td><td>{E(a.ApplicationNumber)}</td></tr>
<tr><td><strong>Employee</strong></td><td>{E(a.EmployeeName)} ({E(a.EmployeeId)})</td></tr>
<tr><td><strong>Certification</strong></td><td>{E(a.CertificationName)} ({E(a.ExamCode)})</td></tr>
<tr><td><strong>Provider</strong></td><td>{E(a.Provider)}</td></tr>
<tr><td><strong>Sponsorship reference number</strong></td><td>{E(a.SponsorshipReferenceNumber)}</td></tr>
<tr><td><strong>Assessment outcome</strong></td><td>{E(outcome)}</td></tr>
<tr><td><strong>Sponsorship approved amount</strong></td><td>{_templates.Money(a.ApprovedAmount)}</td></tr>
<tr><td><strong>Actual amount paid</strong></td><td>{_templates.Money(a.ActualAmountPaid)}</td></tr>
<tr><td><strong>Documents analysed / missing</strong></td><td>{data.DocumentsAnalyzed} / {data.DocumentsMissing}</td></tr>
</table>
{CtaHtml($"/hr/claims/{a.ApplicationId}", "Open HR claim")}
<p><strong>Important:</strong> The AI-generated assessment is advisory only. It is not an approval or rejection. The final organizational decision must be made by an authorized HR reviewer.</p>
<p>Thanking you,<br/><strong>Learning &amp; Development Team</strong><br/><strong>YASH Technologies</strong></p>";
        var plain = $"TNI Intelligence - Confidential HR Communication\n{subject}\n\nEmployee: {a.EmployeeName} ({a.EmployeeId})\nApplication ID: {a.ApplicationNumber}\nCertification: {a.CertificationName} ({a.ExamCode})\nProvider: {a.Provider}\nSponsorship reference number: {a.SponsorshipReferenceNumber ?? "Not available"}\nOutcome: {outcome}\nSponsorship approved amount: {_templates.Money(a.ApprovedAmount)}\nActual amount paid: {_templates.Money(a.ActualAmountPaid)}\n\nThe HR assessment PDF is attached. The AI assessment is advisory only; final decision must be made by authorized HR.\n\nLearning & Development Team\nYASH Technologies";
        return (subject, _templates.Wrap(subject, body, "Confidential HR Communication"), plain);
    }

    private string CtaHtml(string path, string text)
    {
        var url = _templates.PublicUrl(path);
        return url is null ? string.Empty :
            $"<p><a href=\"{System.Net.WebUtility.HtmlEncode(url)}\" style=\"display:inline-block;background-color:#2563eb !important;color:#ffffff !important;text-decoration:none;font-weight:700;padding:12px 20px;border-radius:12px;box-shadow:0 10px 24px rgba(37,99,235,.28)\">{System.Net.WebUtility.HtmlEncode(text)}</a></p>";
    }

    private async Task SafeMarkFailedAsync(Guid id, string code)
    {
        try { await deliveries.MarkFailedAsync(id, code, CancellationToken.None); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not persist email delivery failure. DeliveryId={DeliveryId} ErrorCode={ErrorCode}", id, code);
        }
    }

    private static string RecipientDomain(string email)
    {
        var at = email.LastIndexOf('@');
        return at >= 0 && at < email.Length - 1 ? email[(at + 1)..] : "unknown";
    }

    private static string Classify(Exception ex) => ex switch
    {
        OperationCanceledException => "Cancelled",
        _ when ex.Message.Contains("Missing email setting", StringComparison.OrdinalIgnoreCase) ||
               ex.Message.Contains("SmtpPort is invalid", StringComparison.OrdinalIgnoreCase) => "SmtpConfigurationMissing",
        _ when ex.Message == "SmtpAuthenticationFailed" => "SmtpAuthenticationFailed",
        _ when ex.Message == "SmtpTimeout" || ex is TimeoutException => "SmtpTimeout",
        System.Net.Sockets.SocketException => "SmtpTransientFailure",
        _ when ex.Message == "AttachmentStorageFailed" => "AttachmentStorageFailed",
        MailKit.Security.AuthenticationException => "SmtpAuthenticationFailed",
        MailKit.Net.Smtp.SmtpCommandException smtp when smtp.StatusCode is MailKit.Net.Smtp.SmtpStatusCode.AuthenticationRequired or MailKit.Net.Smtp.SmtpStatusCode.AuthenticationMechanismTooWeak => "SmtpAuthenticationFailed",
        // Permanent recipient/provider rejection (e.g. Mailinator abuse
        // block / 5xx) must surface as a delivery issue, not generic retry.
        MailKit.Net.Smtp.SmtpCommandException smtp when (int)smtp.StatusCode >= 500 => "RecipientRejected",
        MailKit.Net.Smtp.SmtpCommandException smtp when (int)smtp.StatusCode >= 400 => "SmtpTransientFailure",
        _ when ex.Message == "ReportAttachmentInvalid" => "AttachmentInvalid",
        _ when ex.Message == "ReportAttachmentIntegrityFailed" => "AttachmentIntegrityFailed",
        _ when ex.Message.Contains("NoAuthorizedHrRecipientsConfigured", StringComparison.Ordinal) => "HrRecipientUnavailable",
        _ => "SmtpOrDeliveryFailed"
    };
}
