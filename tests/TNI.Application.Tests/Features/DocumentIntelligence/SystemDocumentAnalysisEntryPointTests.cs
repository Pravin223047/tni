using Microsoft.Extensions.Logging;
using Moq;
using TNI.Application.Abstractions.Documents;
using TNI.Application.Abstractions.Identity;
using TNI.Application.Abstractions.Persistence;
using TNI.Application.Abstractions.Storage;
using TNI.Application.Features.DocumentIntelligence.Commands.AnalyzeApplicationDocument;
using TNI.Application.Features.DocumentIntelligence.DTOs;
using TNI.Domain.Entities;
using TNI.Domain.Enums;

namespace TNI.Application.Tests.Features.DocumentIntelligence;

public sealed class SystemDocumentAnalysisEntryPointTests
{
    private static TniApplication CreateApplication(Guid userId) => TniApplication.Create(
        userId, "EMP-200", "TNI-TEST-002", "Azure Developer", "Microsoft", "AZ-204",
        "Certification", DateTime.UtcNow.Date, "Passed", 10000m, "APR-2", DateTime.UtcNow.Date,
        null, 10000m, 0m, 0m, 10000m, null);

    private static TniApplicationDocument CreateDocument(Guid applicationId, Guid uploaderId) =>
        TniApplicationDocument.Create(applicationId, uploaderId, TniDocumentType.ExamCertificate,
            "certificate.pdf", "documents/certificate.pdf", new string('b', 64),
            "application/pdf", 1024);

    [Fact]
    public async Task Handle_RejectsEmployeeWhoDoesNotOwnApplication()
    {
        var ownerId = Guid.NewGuid();
        var application = CreateApplication(ownerId);
        var applications = new Mock<ITniApplicationRepository>();
        applications.Setup(x => x.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(application);
        var documents = new Mock<ITniApplicationDocumentRepository>();
        var current = new Mock<ICurrentEmployeeService>();
        current.Setup(x => x.GetCurrentEmployeeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CurrentEmployee(Guid.NewGuid(), "EMP-OTHER"));
        var handler = CreateHandler(applications, documents, current, out _, out _, out _, out _, out _, out _, out _, out _, out _);

        var result = await handler.Handle(new AnalyzeApplicationDocumentCommand(application.Id, Guid.NewGuid()), default);

        Assert.Null(result);
        documents.Verify(x => x.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AnalyzeAsSystemAsync_UsesApplicationEmployeeIdWithoutCurrentEmployeeContext()
    {
        var employeeUserId = Guid.NewGuid();
        var application = CreateApplication(employeeUserId);
        var document = CreateDocument(application.Id, employeeUserId);
        var applications = new Mock<ITniApplicationRepository>();
        applications.Setup(x => x.GetByIdAsync(application.Id, It.IsAny<CancellationToken>())).ReturnsAsync(application);
        var documents = new Mock<ITniApplicationDocumentRepository>();
        documents.Setup(x => x.GetByIdAsync(document.Id, It.IsAny<CancellationToken>())).ReturnsAsync(document);
        documents.Setup(x => x.TryAcquireAnalysisLeaseAsync(document.Id, It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var current = new Mock<ICurrentEmployeeService>(MockBehavior.Strict);
        var handler = CreateHandler(applications, documents, current, out var storage, out var content, out var semantic,
            out var normalizer, out var raw, out var semanticRepo, out var normalized, out var unit, out var logger);
        storage.Setup(x => x.OpenReadAsync(document.StorageKey, It.IsAny<CancellationToken>())).ReturnsAsync(new MemoryStream([1, 2, 3]));
        content.Setup(x => x.ExtractAsync(It.IsAny<Stream>(), It.IsAny<DocumentExtractionPurpose>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DocumentContentExtractionResult { ModelId = "model-1", Content = new DocumentContent { Text = "certificate" } });
        semantic.Setup(x => x.ExtractAsync(document.DocumentType, It.IsAny<DocumentContent>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SemanticDocumentExtractionResult { ProviderName = "test", ModelId = "semantic-1" });
        normalizer.Setup(x => x.Normalize(document.DocumentType, It.IsAny<DocumentContent>()))
            .Returns(new NormalizedDocumentData { DocumentType = "ExamCertificate" });
        unit.Setup(x => x.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task>>(), It.IsAny<CancellationToken>()))
            .Returns((Func<CancellationToken, Task> operation, CancellationToken token) => operation(token));
        raw.Setup(x => x.AddAsync(It.IsAny<TniDocumentExtraction>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        semanticRepo.Setup(x => x.AddAsync(It.IsAny<TniSemanticDocumentExtraction>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        normalized.Setup(x => x.AddAsync(It.IsAny<TniNormalizedDocumentExtraction>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        unit.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        documents.Setup(x => x.ReleaseAnalysisLeaseAsync(document.Id, It.IsAny<Guid>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var result = await handler.AnalyzeAsSystemAsync(application.Id, document.Id, "corr-analysis-system");

        Assert.NotNull(result);
        current.Verify(x => x.GetCurrentEmployeeAsync(It.IsAny<CancellationToken>()), Times.Never);
        logger.Verify(x => x.Log(LogLevel.Information, It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((v, _) => v.ToString()!.Contains("EmployeeId=EMP-200") && v.ToString()!.Contains("ActorRole=System") && v.ToString()!.Contains("corr-analysis-system")),
            It.IsAny<Exception>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }

    private static AnalyzeApplicationDocumentCommandHandler CreateHandler(
        Mock<ITniApplicationRepository> applications,
        Mock<ITniApplicationDocumentRepository> documents,
        Mock<ICurrentEmployeeService> current,
        out Mock<IDocumentStorageService> storage,
        out Mock<IDocumentContentExtractor> content,
        out Mock<IDocumentSemanticExtractor> semantic,
        out Mock<IDocumentDataNormalizer> normalizer,
        out Mock<ITniDocumentExtractionRepository> raw,
        out Mock<ITniSemanticDocumentExtractionRepository> semanticRepo,
        out Mock<ITniNormalizedDocumentExtractionRepository> normalized,
        out Mock<IUnitOfWork> unit,
        out Mock<ILogger<AnalyzeApplicationDocumentCommandHandler>> logger)
    {
        storage = new(); content = new(); semantic = new(); normalizer = new(); raw = new();
        semanticRepo = new(); normalized = new(); unit = new(); logger = new();
        return new AnalyzeApplicationDocumentCommandHandler(applications.Object, documents.Object,
            raw.Object, semanticRepo.Object, normalized.Object, current.Object, storage.Object,
            content.Object, semantic.Object, normalizer.Object, unit.Object, logger.Object);
    }
}
