using Microsoft.Extensions.Logging;
using Moq;
using TNI.Application.Abstractions.Identity;
using TNI.Application.Abstractions.Persistence;
using TNI.Application.Abstractions.Verification;
using TNI.Application.Features.DocumentVerification.Commands.VerifyApplicationDocument;
using TNI.Domain.Entities;
using TNI.Domain.Enums;

namespace TNI.Application.Tests.Features.DocumentVerification;

public sealed class SystemDocumentVerificationEntryPointTests
{
    private static TniApplication CreateApplication(Guid userId) => TniApplication.Create(
        userId, "EMP-100", "TNI-TEST-001", "Azure Developer", "Microsoft", "AZ-204",
        "Certification", DateTime.UtcNow.Date, "Passed", 10000m, "APR-1", DateTime.UtcNow.Date,
        null, 10000m, 0m, 0m, 10000m, null);

    private static TniApplicationDocument CreateDocument(Guid applicationId, Guid uploaderId) =>
        TniApplicationDocument.Create(applicationId, uploaderId, TniDocumentType.ExamCertificate,
            "certificate.pdf", "documents/certificate.pdf", new string('a', 64),
            "application/pdf", 1024);

    [Fact]
    public async Task Handle_RejectsEmployeeWhoDoesNotOwnApplication()
    {
        var ownerId = Guid.NewGuid();
        var callerId = Guid.NewGuid();
        var application = CreateApplication(ownerId);
        var applications = new Mock<ITniApplicationRepository>();
        applications.Setup(x => x.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(application);
        var documents = new Mock<ITniApplicationDocumentRepository>();
        var current = new Mock<ICurrentEmployeeService>();
        current.Setup(x => x.GetCurrentEmployeeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CurrentEmployee(callerId, "EMP-OTHER"));
        var unit = new Mock<IUnitOfWork>();
        var verifier = new Mock<IDocumentVerificationService>();
        var logger = new Mock<ILogger<VerifyApplicationDocumentCommandHandler>>();
        var handler = new VerifyApplicationDocumentCommandHandler(
            applications.Object, documents.Object, current.Object, unit.Object, verifier.Object, logger.Object);

        var result = await handler.Handle(new VerifyApplicationDocumentCommand(Guid.NewGuid(), Guid.NewGuid()), default);

        Assert.Null(result);
        documents.Verify(x => x.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        verifier.Verify(x => x.VerifyAsync(It.IsAny<TniApplicationDocument>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task VerifyAsSystemAsync_DoesNotResolveEmployee_AndRequiresReviewIsNotSuccess()
    {
        var userId = Guid.NewGuid();
        var application = CreateApplication(userId);
        var document = CreateDocument(application.Id, userId);
        var applications = new Mock<ITniApplicationRepository>();
        applications.Setup(x => x.GetByIdAsync(application.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(application);
        var documents = new Mock<ITniApplicationDocumentRepository>();
        documents.Setup(x => x.GetByIdAsync(document.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(document);
        var current = new Mock<ICurrentEmployeeService>(MockBehavior.Strict);
        var unit = new Mock<IUnitOfWork>();
        unit.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        var verifier = new Mock<IDocumentVerificationService>();
        verifier.Setup(x => x.VerifyAsync(document, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DocumentVerificationResult(DocumentVerificationStatus.RequiresReview,
                "Automated verification is not configured; manual review is required."));
        var logger = new Mock<ILogger<VerifyApplicationDocumentCommandHandler>>();
        var handler = new VerifyApplicationDocumentCommandHandler(
            applications.Object, documents.Object, current.Object, unit.Object, verifier.Object, logger.Object);

        var result = await handler.VerifyAsSystemAsync(application.Id, document.Id, "corr-3a2bi-test");

        Assert.NotNull(result);
        Assert.Equal(DocumentVerificationStatus.RequiresReview, result.Status);
        Assert.False(result.IsVerified);
        Assert.False(result.IsSuccess);
        current.Verify(x => x.GetCurrentEmployeeAsync(It.IsAny<CancellationToken>()), Times.Never);
        verifier.Verify(x => x.VerifyAsync(document, It.IsAny<CancellationToken>()), Times.Once);
        logger.Verify(x => x.Log(
            LogLevel.Information,
            It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((v, _) => v.ToString()!.Contains("ActorRole=System") && v.ToString()!.Contains("corr-3a2bi-test")),
            It.IsAny<Exception>(),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }
}
