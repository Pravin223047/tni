using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TNI.Application.Abstractions.Persistence;
using TNI.Application.Abstractions.Reports;
using TNI.Application.Abstractions.Storage;
using TNI.Domain.Entities;
using TNI.Domain.Enums;

namespace TNI.Infrastructure.Reports;

/// <summary>
/// Generates the two audience-specific PDFs independently and persists them under
/// deterministic keys. The report metadata row is the durable artifact truth;
/// lifecycle state is reconciled against it after partial failures.
/// </summary>
public sealed class ApplicationReportOrchestrator : IApplicationReportOrchestrator
{
    private const long MaximumReportBytes = 15 * 1024 * 1024;
    private const string PdfContentType = "application/pdf";

    private readonly IApplicationReportDataProvider _dataProvider;
    private readonly IApplicationReportGenerator _generator;
    private readonly IDocumentStorageService _storage;
    private readonly ITniApplicationReportRepository _reports;
    private readonly ITniReportGenerationRepository _generations;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<ApplicationReportOrchestrator> _logger;

    public ApplicationReportOrchestrator(
        IApplicationReportDataProvider dataProvider,
        IApplicationReportGenerator generator,
        IDocumentStorageService storage,
        ITniApplicationReportRepository reports,
        ITniReportGenerationRepository generations,
        IUnitOfWork unitOfWork,
        ILogger<ApplicationReportOrchestrator> logger)
    {
        _dataProvider = dataProvider ?? throw new ArgumentNullException(nameof(dataProvider));
        _generator = generator ?? throw new ArgumentNullException(nameof(generator));
        _storage = storage ?? throw new ArgumentNullException(nameof(storage));
        _reports = reports ?? throw new ArgumentNullException(nameof(reports));
        _generations = generations ?? throw new ArgumentNullException(nameof(generations));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task GenerateAllAsync(
        Guid assessmentId,
        CancellationToken cancellationToken = default)
    {
        if (assessmentId == Guid.Empty)
            throw new ArgumentException("A valid assessment ID is required.", nameof(assessmentId));

        await GenerateOneAsync(assessmentId, TniReportType.Employee, cancellationToken);
        await GenerateOneAsync(assessmentId, TniReportType.HR, cancellationToken);
    }

    private async Task GenerateOneAsync(
        Guid assessmentId,
        TniReportType reportType,
        CancellationToken cancellationToken)
    {
        // Fetch audience-specific data before claiming so the authoritative ApplicationId
        // is available for the lifecycle record. The PDF generator separately obtains the
        // same audience DTO and never receives the other audience's data.
        var applicationId = reportType == TniReportType.Employee
            ? (await _dataProvider.GetEmployeeReportDataAsync(assessmentId, cancellationToken))
                .Application.ApplicationId
            : (await _dataProvider.GetHrReportDataAsync(assessmentId, cancellationToken))
                .Application.ApplicationId;

        if (applicationId == Guid.Empty)
            throw new InvalidOperationException("The report data provider returned an invalid application ID.");

        var generation = await _generations.GetOrCreateAsync(
            applicationId, assessmentId, reportType, cancellationToken);

        var existingReports = await _reports.GetByAssessmentIdAsync(
            assessmentId, cancellationToken);
        var existing = existingReports.SingleOrDefault(x => x.ReportType == reportType);

        if (existing is not null)
        {
            await ReconcileCompletedArtifactAsync(generation.Id, generation.Status, assessmentId, reportType, cancellationToken);
            return;
        }

        if (!await _generations.TryClaimAsync(generation.Id, cancellationToken))
        {
            _logger.LogInformation(
                "Report generation is already claimed. AssessmentId={AssessmentId} ReportType={ReportType}",
                assessmentId, reportType);
            return;
        }

        var storageKey = BuildStorageKey(assessmentId, reportType);
        try
        {
            var pdf = reportType == TniReportType.Employee
                ? await _generator.GenerateEmployeeReportAsync(assessmentId, cancellationToken)
                : await _generator.GenerateHrReportAsync(assessmentId, cancellationToken);

            ValidatePdfPayload(pdf);

            var expectedHash = Convert.ToHexString(SHA256.HashData(pdf)).ToLowerInvariant();
            await using var content = new MemoryStream(pdf, writable: false);
            var stored = await _storage.SaveAtAsync(
                content,
                storageKey,
                MaximumReportBytes,
                PdfContentType,
                cancellationToken);

            ValidateStoredArtifact(stored, storageKey, pdf.LongLength, expectedHash);

            var report = TniApplicationReport.Create(
                applicationId,
                assessmentId,
                reportType,
                storageKey,
                stored.FileSizeBytes,
                stored.Sha256Hash);

            await _reports.AddAsync(report, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            await _generations.MarkCompletedAsync(generation.Id, cancellationToken);

            _logger.LogInformation(
                "Report artifact persisted. AssessmentId={AssessmentId} ReportType={ReportType} Bytes={Bytes} Sha256={Sha256}",
                assessmentId, reportType, stored.FileSizeBytes, stored.Sha256Hash);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await TryMarkFailedAsync(generation.Id, "Cancelled");
            throw;
        }
        catch (Exception exception)
        {
            var errorCode = Classify(exception);
            await TryMarkFailedAsync(generation.Id, errorCode);
            _logger.LogError(
                exception,
                "Report generation failed. AssessmentId={AssessmentId} ReportType={ReportType} ErrorCode={ErrorCode}",
                assessmentId, reportType, errorCode);
            throw;
        }
    }

    private async Task ReconcileCompletedArtifactAsync(
        Guid generationId,
        TniReportGenerationStatus status,
        Guid assessmentId,
        TniReportType reportType,
        CancellationToken cancellationToken)
    {
        if (status == TniReportGenerationStatus.Completed)
            return;

        // A committed artifact metadata row is authoritative. It proves Blob upload
        // and metadata persistence already completed. If lifecycle completion failed,
        // finish that transition without regenerating or re-uploading the PDF.
        if (status is TniReportGenerationStatus.Pending or TniReportGenerationStatus.Failed)
        {
            var claimed = await _generations.TryClaimAsync(generationId, cancellationToken);
            if (!claimed)
            {
                _logger.LogInformation(
                    "Existing report artifact found while lifecycle claim was unavailable. AssessmentId={AssessmentId} ReportType={ReportType}",
                    assessmentId, reportType);
                return;
            }
        }

        await _generations.MarkCompletedAsync(generationId, cancellationToken);
        _logger.LogInformation(
            "Reconciled completed report lifecycle from persisted artifact metadata. AssessmentId={AssessmentId} ReportType={ReportType}",
            assessmentId, reportType);
    }

    private async Task TryMarkFailedAsync(Guid generationId, string errorCode)
    {
        try
        {
            // Failure-state persistence must be attempted even when the request token
            // was cancelled. A later invocation can retry Failed or reclaim stale Processing.
            await _generations.MarkFailedAsync(generationId, errorCode, CancellationToken.None);
        }
        catch (Exception stateException)
        {
            _logger.LogError(
                stateException,
                "Could not persist report failure state. GenerationId={GenerationId} ErrorCode={ErrorCode}",
                generationId, errorCode);
        }
    }

    private static string BuildStorageKey(Guid assessmentId, TniReportType reportType)
    {
        var audience = reportType == TniReportType.Employee ? "employee" : "hr";
        return $"reports/{assessmentId:N}/{audience}.pdf";
    }

    private static void ValidatePdfPayload(byte[]? pdf)
    {
        if (pdf is null || pdf.Length < 5 || pdf.Length > MaximumReportBytes ||
            !pdf.AsSpan(0, 5).SequenceEqual("%PDF-"u8))
        {
            throw new InvalidOperationException("ReportPayloadInvalid");
        }
    }

    private static void ValidateStoredArtifact(
        StoredDocumentResult stored,
        string expectedKey,
        long expectedLength,
        string expectedHash)
    {
        if (!string.Equals(stored.StorageKey, expectedKey, StringComparison.Ordinal) ||
            stored.FileSizeBytes != expectedLength ||
            !string.Equals(stored.Sha256Hash, expectedHash, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("StoredReportIntegrityCheckFailed");
        }
    }

    private static string Classify(Exception exception) => exception switch
    {
        DbUpdateException => "DatabasePersistenceFailed",
        IOException => "BlobStorageFailed",
        OperationCanceledException => "Cancelled",
        _ when exception.Message == "ReportPayloadInvalid" => "ReportPayloadInvalid",
        _ when exception.Message == "StoredReportIntegrityCheckFailed" => "StorageIntegrityFailed",
        _ => "ReportGenerationFailed"
    };
}
