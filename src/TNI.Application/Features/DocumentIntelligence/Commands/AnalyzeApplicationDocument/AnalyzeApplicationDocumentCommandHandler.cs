using System.Linq;

using System.Text.Json;

using MediatR;
using Microsoft.Extensions.Logging;

using TNI.Application.Abstractions.Documents;
using TNI.Application.Features.DocumentIntelligence;

using TNI.Application.Abstractions.Identity;

using TNI.Application.Abstractions.Persistence;

using TNI.Application.Abstractions.Storage;

using TNI.Domain.Entities;

using TNI.Domain.Enums;

namespace TNI.Application.Features.DocumentIntelligence.Commands.AnalyzeApplicationDocument;

public sealed class AnalyzeApplicationDocumentCommandHandler

    : ISystemDocumentAnalysisService, IRequestHandler<

        AnalyzeApplicationDocumentCommand,

        AnalyzeApplicationDocumentResult?>

{

    private readonly ITniApplicationRepository _applicationRepository;

    private readonly ITniApplicationDocumentRepository _documentRepository;

    private readonly ITniDocumentExtractionRepository _extractionRepository;

    private readonly ITniSemanticDocumentExtractionRepository

        _semanticExtractionRepository;

    private readonly ITniNormalizedDocumentExtractionRepository

        _normalizedExtractionRepository;

    private readonly ICurrentEmployeeService _currentEmployeeService;

    private readonly IDocumentStorageService _documentStorageService;

    private readonly IDocumentContentExtractor _documentContentExtractor;

    private readonly IDocumentSemanticExtractor _documentSemanticExtractor;

    private readonly IDocumentDataNormalizer _documentDataNormalizer;

    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<AnalyzeApplicationDocumentCommandHandler> _logger;

    private static readonly JsonSerializerOptions JsonOptions =

        new(JsonSerializerDefaults.Web);

    public AnalyzeApplicationDocumentCommandHandler(

        ITniApplicationRepository applicationRepository,

        ITniApplicationDocumentRepository documentRepository,

        ITniDocumentExtractionRepository extractionRepository,

        ITniSemanticDocumentExtractionRepository semanticExtractionRepository,

        ITniNormalizedDocumentExtractionRepository normalizedExtractionRepository,

        ICurrentEmployeeService currentEmployeeService,

        IDocumentStorageService documentStorageService,

        IDocumentContentExtractor documentContentExtractor,

        IDocumentSemanticExtractor documentSemanticExtractor,

        IDocumentDataNormalizer documentDataNormalizer,

        IUnitOfWork unitOfWork,
        ILogger<AnalyzeApplicationDocumentCommandHandler> logger)

    {

        _applicationRepository = applicationRepository;

        _documentRepository = documentRepository;

        _extractionRepository = extractionRepository;

        _semanticExtractionRepository = semanticExtractionRepository;

        _normalizedExtractionRepository = normalizedExtractionRepository;

        _currentEmployeeService = currentEmployeeService;

        _documentStorageService = documentStorageService;

        _documentContentExtractor = documentContentExtractor;

        _documentSemanticExtractor = documentSemanticExtractor;

        _documentDataNormalizer = documentDataNormalizer;

        _unitOfWork = unitOfWork;
        _logger = logger;

    }

    public async Task<AnalyzeApplicationDocumentResult?> Handle(
        AnalyzeApplicationDocumentCommand request,
        CancellationToken cancellationToken)
    {
        if (request.ApplicationId == Guid.Empty || request.DocumentId == Guid.Empty)
            throw new ArgumentException("Valid application and document IDs are required.");

        var employee = await _currentEmployeeService.GetCurrentEmployeeAsync(cancellationToken);
        var application = await _applicationRepository.GetByIdAsync(request.ApplicationId, cancellationToken);
        if (application is null || application.EmployeeUserId != employee.UserId)
            return null;

        var document = await _documentRepository.GetByIdAsync(request.DocumentId, cancellationToken);
        if (!IsEligibleDocument(document, request.ApplicationId))
            return null;

        if (application.Status is TniApplicationStatus.Approved or TniApplicationStatus.Rejected
            or TniApplicationStatus.Draft)
            throw new InvalidOperationException("Closed or draft claims cannot re-run document analysis.");
        return await AnalyzeCoreAsync(application, document!, "Employee", $"employee:{employee.UserId:N}", cancellationToken, true);
    }

    // Trusted application-layer entry point. It deliberately does not resolve or impersonate a current employee.
    public Task<AnalyzeApplicationDocumentResult?> AnalyzeAsSystemAsync(
        Guid applicationId, Guid documentId, string correlationId,
        CancellationToken cancellationToken = default) =>
        AnalyzeAsSystemAsync(applicationId, documentId, correlationId, cancellationToken, false);

    public async Task<AnalyzeApplicationDocumentResult?> AnalyzeAsSystemAsync(
        Guid applicationId, Guid documentId, string correlationId,
        CancellationToken cancellationToken, bool forceRefresh)
    {
        if (applicationId == Guid.Empty || documentId == Guid.Empty)
            throw new ArgumentException("Valid application and document IDs are required.");
        if (string.IsNullOrWhiteSpace(correlationId))
            throw new ArgumentException("A correlation ID is required.", nameof(correlationId));

        var application = await _applicationRepository.GetByIdAsync(applicationId, cancellationToken);
        if (application is null) return null;
        var document = await _documentRepository.GetByIdAsync(documentId, cancellationToken);
        if (!IsEligibleDocument(document, applicationId)) return null;

        return await AnalyzeCoreAsync(application, document!, "System", correlationId, cancellationToken, forceRefresh);
    }

    private static bool IsEligibleDocument(TniApplicationDocument? document, Guid applicationId) =>
        document is not null && document.ApplicationId == applicationId &&
        (document.IsCurrent || document.IsPendingReplacement);

    private async Task<AnalyzeApplicationDocumentResult?> AnalyzeCoreAsync(
        TniApplication application, TniApplicationDocument document,
        string actorRole, string correlationId, CancellationToken cancellationToken,
        bool forceRefresh = false)
    {
        if (application.Status is TniApplicationStatus.Approved or TniApplicationStatus.Rejected
            or TniApplicationStatus.Draft)
            throw new InvalidOperationException("Closed or draft claims cannot re-run document analysis.");
        // Automatic processing must not replace verified/manual evidence with
        // a poorer extraction. Explicit HR/employee re-run forces refresh;
        // assessment also selects the best historical extraction.
        if (!forceRefresh && document.VerificationStatus == DocumentVerificationStatus.Verified)
        {
            var preserved = await _extractionRepository.GetLatestByDocumentIdAsync(document.Id, cancellationToken);
            if (preserved is not null &&
                await _normalizedExtractionRepository.GetByExtractionIdAsync(preserved.Id, cancellationToken) is not null)
                return new AnalyzeApplicationDocumentResult(preserved.Id, document.Id,
                    preserved.ModelId, 0, 0, 0, preserved.AnalyzedAt);
        }

        _logger.LogInformation(
            "Starting document analysis. ApplicationId={ApplicationId}, DocumentId={DocumentId}, EmployeeId={EmployeeId}, ActorRole={ActorRole}, CorrelationId={CorrelationId}",
            application.Id, document.Id, application.EmployeeId, actorRole, correlationId);

        var leaseId = Guid.NewGuid();
        var leaseNow = DateTime.UtcNow;
        var acquired = await _documentRepository.TryAcquireAnalysisLeaseAsync(
            document.Id, leaseId, leaseNow, leaseNow.AddHours(2), cancellationToken);
        if (!acquired)
        {
            var existingExtraction = await _extractionRepository.GetLatestByDocumentIdAsync(document.Id, cancellationToken);
            if (existingExtraction is not null)
                return new AnalyzeApplicationDocumentResult(existingExtraction.Id, document.Id, existingExtraction.ModelId, 0, 0, 0, existingExtraction.AnalyzedAt);
            throw new DocumentAnalysisInProgressException();
        }

        try
        {
            var extractionPurpose =

                document.DocumentType == TniDocumentType.ExamPaymentReceipt

                    ? DocumentExtractionPurpose.Receipt

                    : DocumentExtractionPurpose.Layout;

            await using var documentStream =

                await _documentStorageService.OpenReadAsync(

                    document.StorageKey,

                    cancellationToken);

            // Stage 1: Extract raw document content.

            var extractionResult =

                await _documentContentExtractor.ExtractAsync(

                    documentStream,

                    extractionPurpose,

                    cancellationToken);

            var extractedContent = extractionResult.Content;

            // Stage 2: Interpret extracted content semantically.

            var semanticResult =

                await _documentSemanticExtractor.ExtractAsync(

                    document.DocumentType,

                    extractedContent,

                    cancellationToken);

            // Preserve original OCR content and replace only the fields

            // used by the normalizer with validated semantic fields.

            var semanticContent = extractedContent with

            {

                Fields = semanticResult.Fields

                    .Select(field => new DocumentContentField

                    {

                        Name = field.Name,

                        Value = field.Value ?? string.Empty,

                        Confidence = field.Confidence,

                        PageNumber = field.PageNumber

                    })

                    .ToList()

            };

            // Create raw extraction record.

            var extraction = TniDocumentExtraction.Create(

                document.Id,

                extractionResult.ModelId,

                extractedContent.Text,

                JsonSerializer.Serialize(

                    extractedContent.Fields,

                    JsonOptions),

                JsonSerializer.Serialize(

                    extractedContent.Pages,

                    JsonOptions),

                JsonSerializer.Serialize(

                    extractedContent.Tables,

                    JsonOptions));

            // Create semantic extraction record linked to the raw extraction.

            var semanticExtraction =

                TniSemanticDocumentExtraction.Create(

                    extraction.Id,

                    document.DocumentType,

                    semanticResult.ProviderName,

                    semanticResult.ModelId,

                    JsonSerializer.Serialize(

                        semanticResult.Fields,

                        JsonOptions),

                    semanticResult.OverallConfidence);

            // Stage 3: Normalize using semantic fields.

            var normalizedData = _documentDataNormalizer.Normalize(

                document.DocumentType,

                semanticContent);

            var normalizedExtraction =

                TniNormalizedDocumentExtraction.Create(

                    extraction.Id,

                    normalizedData.DocumentType,

                    JsonSerializer.Serialize(

                        normalizedData,

                        JsonOptions),

                    JsonSerializer.Serialize(

                        normalizedData.MissingFields,

                        JsonOptions),

                    normalizedData.OverallConfidence);

            // Persist all three records atomically.

            await _unitOfWork.ExecuteInTransactionAsync(

                async transactionCancellationToken =>

                {

                    await _extractionRepository.AddAsync(

                        extraction,

                        transactionCancellationToken);

                    await _semanticExtractionRepository.AddAsync(

                        semanticExtraction,

                        transactionCancellationToken);

                    await _normalizedExtractionRepository.AddAsync(

                        normalizedExtraction,

                        transactionCancellationToken);

                    await _unitOfWork.SaveChangesAsync(

                        transactionCancellationToken);

                },

                cancellationToken);

            return new AnalyzeApplicationDocumentResult(
                extraction.Id,
                document.Id,
                extractionResult.ModelId,
                extractedContent.Fields.Count,
                extractedContent.Pages.Count,
                extractedContent.Tables.Count,
                extraction.AnalyzedAt);
        }
        finally
        {
            await _documentRepository.ReleaseAnalysisLeaseAsync(document.Id, leaseId, CancellationToken.None);
        }

    }

}
 