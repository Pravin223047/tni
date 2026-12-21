using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using TNI.Application.Abstractions.Email;
using TNI.Application.Abstractions.Persistence;
using TNI.Application.Abstractions.Storage;
using TNI.Domain.Enums;
using TNI.Infrastructure.Persistence.Context;

namespace TNI.Infrastructure.Services.Email;

public sealed class ReportEmailDeliveryService(
    TNIIntelligenceDbContext db,
    ITniReportEmailDeliveryRepository deliveries,
    IReportEmailRecipientProvider recipients,
    IReportEmailSender sender,
    IDocumentStorageService storage,
    IConfiguration configuration,
    ILogger<ReportEmailDeliveryService> logger) : IReportEmailDeliveryService
{
    private const long DefaultMaxAttachmentBytes = 15 * 1024 * 1024;

    public async Task SendReportsAsync(Guid assessmentId, CancellationToken ct = default)
    {
        if (assessmentId == Guid.Empty) throw new ArgumentException("Assessment ID is required.", nameof(assessmentId));

        var reports = await db.TniApplicationReports.AsNoTracking()
            .Where(x => x.AssessmentId == assessmentId)
            .ToListAsync(ct);

        var employeeReport = reports.SingleOrDefault(x => x.ReportType == TniReportType.Employee);
        var hrReport = reports.SingleOrDefault(x => x.ReportType == TniReportType.HR);

        if (employeeReport is not null)
        {
            var employeeRecipient = await recipients.GetEmployeeRecipientAsync(employeeReport.ApplicationId, ct);
            await DeliverAsync(employeeReport, employeeRecipient, ct);
        }

        if (hrReport is not null)
        {
            var hrRecipients = await recipients.GetAuthorizedHrRecipientsAsync(ct);
            if (hrRecipients.Count == 0)
                throw new InvalidOperationException("NoAuthorizedHrRecipientsConfigured");

            foreach (var recipient in hrRecipients)
                await DeliverAsync(hrReport, recipient, ct);
        }
    }

    private async Task DeliverAsync(
        TNI.Domain.Entities.TniApplicationReport report,
        ReportEmailRecipient recipient,
        CancellationToken ct)
    {
        var row = await deliveries.GetOrCreateAsync(
            report.Id, recipient.UserId, report.ReportType, ct);

        if (row.Status == TniReportEmailDeliveryStatus.Sent)
        {
            logger.LogInformation("Report email already sent. ReportId={ReportId} RecipientUserId={RecipientUserId} ReportType={ReportType}",
                report.Id, recipient.UserId, report.ReportType);
            return;
        }

        if (!recipient.IsEligible || string.IsNullOrWhiteSpace(recipient.Email))
        {
            if (await deliveries.TryClaimAsync(row.Id, ct))
                await deliveries.MarkFailedAsync(row.Id, "RecipientUnavailable", ct);
            logger.LogWarning("Report email recipient unavailable. ReportId={ReportId} RecipientUserId={RecipientUserId} ReportType={ReportType}",
                report.Id, recipient.UserId, report.ReportType);
            return;
        }

        if (!await deliveries.TryClaimAsync(row.Id, ct))
            return;

        try
        {
            await using var stream = await storage.OpenReadAsync(report.StorageKey, ct);
            using var memory = new MemoryStream();
            await stream.CopyToAsync(memory, ct);
            var bytes = memory.ToArray();

            var maxBytes = configuration.GetValue<long>(
                "ReportEmail:MaxAttachmentBytes", DefaultMaxAttachmentBytes);
            if (bytes.Length == 0 || bytes.LongLength > maxBytes)
                throw new InvalidOperationException("ReportAttachmentInvalid");

            var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            if (bytes.LongLength != report.FileSizeBytes ||
                !string.Equals(hash, report.Sha256Hash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("ReportAttachmentIntegrityFailed");

            var audience = report.ReportType == TniReportType.Employee ? "employee" : "hr";
            var subject = report.ReportType == TniReportType.Employee
                ? "Your TNI application assessment report"
                : "TNI application assessment report — HR review";
            var body = report.ReportType == TniReportType.Employee
                ? "<p>Your application assessment report is attached.</p><p>This report is informational. Contact the Learning &amp; Development team if you need clarification.</p>"
                : "<p>The application assessment report for HR review is attached.</p><p>The AI assessment is advisory only. The final organizational decision remains with an authorized HR reviewer.</p>";

            await sender.SendReportAsync(new ReportEmailMessage(
                recipient.Email,
                subject,
                body,
                $"tni-report-{audience}.pdf",
                "application/pdf",
                bytes,
                hash,
                row.MessageId,
                report.ReportType), ct);

            await deliveries.MarkSentAsync(row.Id, ct);
            logger.LogInformation("Report email sent. ReportId={ReportId} RecipientUserId={RecipientUserId} ReportType={ReportType} Sha256={Sha256}",
                report.Id, recipient.UserId, report.ReportType, hash);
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
            logger.LogError(ex, "Report email delivery failed. ReportId={ReportId} RecipientUserId={RecipientUserId} ReportType={ReportType} ErrorCode={ErrorCode}",
                report.Id, recipient.UserId, report.ReportType, code);
            throw;
        }
    }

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
        IOException => "AttachmentStorageFailed",
        OperationCanceledException => "Cancelled",
        _ when ex.Message == "ReportAttachmentInvalid" => "AttachmentInvalid",
        _ when ex.Message == "ReportAttachmentIntegrityFailed" => "AttachmentIntegrityFailed",
        _ => "EmailDeliveryFailed"
    };
}
