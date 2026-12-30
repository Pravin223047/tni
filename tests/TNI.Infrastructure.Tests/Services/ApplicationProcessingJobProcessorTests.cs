using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TNI.Application.Abstractions.Email;
using TNI.Application.Abstractions.Persistence;
using TNI.Application.Abstractions.Verification;
using TNI.Application.Features.Assessment.Models;
using TNI.Application.Features.Assessment.Services;
using TNI.Application.Features.DocumentIntelligence;
using TNI.Application.Features.DocumentIntelligence.Commands.AnalyzeApplicationDocument;
using TNI.Application.Features.DocumentVerification;
using TNI.Domain.Entities;
using TNI.Domain.Enums;
using TNI.Infrastructure.Services.Processing;

namespace TNI.Infrastructure.Tests.Services;

public sealed class ApplicationProcessingJobProcessorTests
{
    [Fact]
    public async Task ProcessAsync_VerifiedDocumentsAndAssessmentMoveApplicationToUnderReview()
    {
        var fixture = new Fixture();
        fixture.SetupVerifiedDocument();

        var result = await fixture.Processor.ProcessAsync(fixture.Application.Id, Guid.NewGuid(), Guid.NewGuid(), "corr-success", CancellationToken.None);

        Assert.Equal(TNI.Application.Abstractions.Processing.ProcessingJobOutcome.Handled, result);
        Assert.Equal(TniApplicationStatus.UnderReview, fixture.Application.Status);
        Assert.Contains(fixture.Events.Items, x => x.EventType == "AssessmentCompleted" && x.ActorRole == "System" && x.CorrelationId == "corr-success");
        Assert.Contains(fixture.Events.Items, x => x.EventType == "UnderReview" && x.ActorRole == "System");
        fixture.Assessment.Verify(x => x.AssessAsSystemAsync(fixture.Application.Id, "corr-success", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ProcessAsync_RequiresReviewMovesToDocumentReviewRequiredAndRecordsDocumentIdentity()
    {
        var fixture = new Fixture();
        fixture.SetupVerifiedDocument();
        fixture.Verification.Setup(x => x.VerifyAsSystemAsync(fixture.Application.Id, fixture.Document.Id, "corr-review", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DocumentVerificationResult(DocumentVerificationStatus.RequiresReview, "Signature needs manual review"));

        var result = await fixture.Processor.ProcessAsync(fixture.Application.Id, Guid.NewGuid(), Guid.NewGuid(), "corr-review", CancellationToken.None);

        Assert.Equal(TNI.Application.Abstractions.Processing.ProcessingJobOutcome.Handled, result);
        Assert.Equal(TniApplicationStatus.DocumentReviewRequired, fixture.Application.Status);
        var reviewEvent = Assert.Single(fixture.Events.Items, x => x.EventType == "DocumentReviewRequired");
        Assert.Equal("System", reviewEvent.ActorRole);
        Assert.Equal("corr-review", reviewEvent.CorrelationId);
        Assert.Contains(fixture.Document.Id.ToString(), reviewEvent.Remarks);
        Assert.Contains(fixture.Document.DocumentType.ToString(), reviewEvent.Remarks);
        fixture.Analysis.Verify(x => x.AnalyzeAsSystemAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        fixture.Assessment.Verify(x => x.AssessAsSystemAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        fixture.Email.Verify(x => x.SendClaimStatusEmailAsync("employee@example.com",
            It.Is<string>(subject => subject.Contains("HR verification required")),
            It.IsAny<string>(), It.IsAny<string>(),
            It.Is<IReadOnlyList<string>>(details => details.Any(d => d.Contains("No action is needed"))),
            It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.Contains(fixture.Events.Items, x => x.EventType == "HrVerificationEmailSent");
        fixture.Jobs.Verify(x => x.UpdateProgressAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), 70,
            "WaitingForHrVerification", It.Is<string>(m => m.Contains("HR verification required")), It.IsAny<CancellationToken>()), Times.Once);

        // Reprocessing the same HR-waiting document set must not resend.
        await fixture.Processor.ProcessAsync(fixture.Application.Id, Guid.NewGuid(), Guid.NewGuid(), "corr-review-again", CancellationToken.None);
        fixture.Email.Verify(x => x.SendClaimStatusEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ProcessAsync_FailedVerificationThrowsSoWorkerCanScheduleDurableRetry()
    {
        var fixture = new Fixture();
        fixture.SetupVerifiedDocument();
        fixture.Verification.Setup(x => x.VerifyAsSystemAsync(fixture.Application.Id, fixture.Document.Id, "corr-fail", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DocumentVerificationResult(DocumentVerificationStatus.Failed, "Temporary provider error"));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            fixture.Processor.ProcessAsync(fixture.Application.Id, Guid.NewGuid(), Guid.NewGuid(), "corr-fail", CancellationToken.None));

        Assert.Contains("retry is permitted", exception.Message);
        Assert.Contains("Others continued", exception.Message);
        Assert.Equal(TniApplicationStatus.Submitted, fixture.Application.Status);
        fixture.Assessment.Verify(x => x.AssessAsSystemAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ProcessAsync_RedeliveryAfterUnderReviewDoesNotRunAssessmentAgain()
    {
        var fixture = new Fixture();
        fixture.SetupVerifiedDocument();

        await fixture.Processor.ProcessAsync(fixture.Application.Id, Guid.NewGuid(), Guid.NewGuid(), "corr-first", CancellationToken.None);
        await fixture.Processor.ProcessAsync(fixture.Application.Id, Guid.NewGuid(), Guid.NewGuid(), "corr-redelivery", CancellationToken.None);

        fixture.Assessment.Verify(x => x.AssessAsSystemAsync(fixture.Application.Id, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        fixture.Analysis.Verify(x => x.AnalyzeAsSystemAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ProcessAsync_OneAnalysisFailureContinuesOthersAndAssessmentWaits()
    {
        var fixture = new Fixture();
        fixture.SetupVerifiedDocument();
        var second = TniApplicationDocument.Create(fixture.Application.Id, fixture.Application.EmployeeUserId,
            TniDocumentType.ExamCertificate, "cert.pdf", "applications/test/cert.pdf", new string('B', 64),
            "application/pdf", 1024);
        fixture.Documents.Setup(x => x.GetByApplicationIdForUpdateAsync(fixture.Application.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<TniApplicationDocument>)new[] { fixture.Document, second });
        fixture.Verification.Setup(x => x.VerifyAsSystemAsync(fixture.Application.Id, second.Id, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DocumentVerificationResult(DocumentVerificationStatus.Verified, "Verified"));
        fixture.Analysis.Setup(x => x.AnalyzeAsSystemAsync(fixture.Application.Id, fixture.Document.Id, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("analysis transient"));
        fixture.Analysis.Setup(x => x.AnalyzeAsSystemAsync(fixture.Application.Id, second.Id, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AnalyzeApplicationDocumentResult(Guid.NewGuid(), second.Id, "test-model", 2, 1, 0, DateTime.UtcNow));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            fixture.Processor.ProcessAsync(fixture.Application.Id, Guid.NewGuid(), Guid.NewGuid(), "corr-continue", CancellationToken.None));

        fixture.Analysis.Verify(x => x.AnalyzeAsSystemAsync(fixture.Application.Id, second.Id, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        fixture.Assessment.Verify(x => x.AssessAsSystemAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        fixture.Jobs.Verify(x => x.UpdateProgressAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), 70, "AutoRetryScheduled", It.Is<string>(m => m.Contains("retry automatically")), It.IsAny<CancellationToken>()), Times.Once);
    }


    [Fact]
    public async Task ProcessAsync_VerifiedPendingReplacementBecomesCurrentAndSupersedesPrevious()
    {
        var fixture = new Fixture();
        fixture.Document.StartProcessing();
        fixture.Document.MarkVerified("HR verified v1");
        var replacement = TniApplicationDocument.CreateReplacement(
            fixture.Application.Id, fixture.Application.EmployeeUserId,
            TniDocumentType.BankStatement, "bank-v2.pdf", "applications/test/bank-v2.pdf",
            new string('C', 64), "application/pdf", 1024, 2);
        replacement.StartProcessing();
        replacement.MarkVerified("HR verified v2");
        fixture.Documents.Setup(x => x.GetByApplicationIdForUpdateAsync(fixture.Application.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<TniApplicationDocument>)new[] { fixture.Document, replacement });
        fixture.Analysis.Setup(x => x.AnalyzeAsSystemAsync(fixture.Application.Id, replacement.Id, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AnalyzeApplicationDocumentResult(Guid.NewGuid(), replacement.Id, "test-model", 2, 1, 0, DateTime.UtcNow));

        await fixture.Processor.ProcessAsync(fixture.Application.Id, Guid.NewGuid(), Guid.NewGuid(), "corr-v2", CancellationToken.None);

        Assert.True(replacement.IsCurrent);
        Assert.False(replacement.IsPendingReplacement);
        Assert.False(fixture.Document.IsCurrent);
        Assert.False(fixture.Document.IsPendingReplacement);
        Assert.Equal(replacement.Id, fixture.Document.ReplacedByDocumentId);
        fixture.UnitOfWork.Verify(x => x.ExecuteInTransactionAsync(
            It.IsAny<Func<CancellationToken, Task>>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.Contains(fixture.Events.Items, x => x.EventType == "DocumentReplacementActivated");
    }

    private sealed class Fixture
    {
        public TniApplication Application { get; } = TniApplication.Create(
            Guid.NewGuid(), "EMP-001", "TNI-TEST-001", "Azure Developer", "Microsoft", "AZ-204", "Certification",
            DateTime.UtcNow.Date.AddDays(-10), "Passed", 10000m, "SP-001", DateTime.UtcNow.Date.AddDays(-20), null,
            10000m, 0m, 0m, 10000m, null);
        public TniApplicationDocument Document { get; }
        public Mock<ITniApplicationRepository> Applications { get; } = new();
        public Mock<ITniApplicationDocumentRepository> Documents { get; } = new();
        public Mock<ISystemDocumentVerificationService> Verification { get; } = new();
        public Mock<ISystemDocumentAnalysisService> Analysis { get; } = new();
        public Mock<ISystemApplicationAssessmentService> Assessment { get; } = new();
        public Mock<IUnitOfWork> UnitOfWork { get; } = new();
        public Mock<ITniApplicationProcessingJobRepository> Jobs { get; } = new();
        public Mock<IReportEmailRecipientProvider> Recipients { get; } = new();
        public Mock<IEmailSender> Email { get; } = new();
        public Mock<IEmailTemplateRenderer> Templates { get; } = new();
        public FakeEvents Events { get; } = new();
        public ApplicationProcessingJobProcessor Processor { get; }

        public Fixture()
        {
            Document = TniApplicationDocument.Create(Application.Id, Application.EmployeeUserId,
                TniDocumentType.BankStatement, "bank.pdf", "applications/test/bank.pdf", new string('A', 64),
                "application/pdf", 1024);
            Applications.Setup(x => x.GetByIdAsync(Application.Id, It.IsAny<CancellationToken>())).ReturnsAsync(Application);
            Documents.Setup(x => x.GetByApplicationIdForUpdateAsync(Application.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync((IReadOnlyList<TniApplicationDocument>)new[] { Document });
            UnitOfWork.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
            UnitOfWork.Setup(x => x.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task>>(), It.IsAny<CancellationToken>()))
                .Returns<Func<CancellationToken, Task>, CancellationToken>((operation, token) => operation(token));
            Analysis.Setup(x => x.AnalyzeAsSystemAsync(Application.Id, Document.Id, It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new AnalyzeApplicationDocumentResult(Guid.NewGuid(), Document.Id, "test-model", 2, 1, 0, DateTime.UtcNow));
            Assessment.Setup(x => x.AssessAsSystemAsync(Application.Id, It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ApplicationAssessmentResult { ApplicationId = Application.Id, DocumentsAnalyzed = 1, DocumentsMissing = 0 });
            Jobs.Setup(x => x.UpdateProgressAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);
            Recipients.Setup(x => x.GetEmployeeRecipientAsync(Application.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ReportEmailRecipient(Application.EmployeeUserId, "employee@example.com", true));
            Email.Setup(x => x.SendClaimStatusEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            Templates.Setup(x => x.PublicUrl(It.IsAny<string>())).Returns("https://example.com/claim");
            Processor = new ApplicationProcessingJobProcessor(Applications.Object, Documents.Object, Verification.Object,
                Analysis.Object, Assessment.Object, UnitOfWork.Object, Events, NullLogger<ApplicationProcessingJobProcessor>.Instance, Jobs.Object,
                Recipients.Object, Email.Object, Templates.Object);
        }

        public void SetupVerifiedDocument() => Verification.Setup(x => x.VerifyAsSystemAsync(Application.Id, Document.Id,
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DocumentVerificationResult(DocumentVerificationStatus.Verified, "Verified"));
    }

    private sealed class FakeEvents : ITniApplicationWorkflowEventWriter
    {
        public List<TniApplicationWorkflowEvent> Items { get; } = [];
        public Task AddAsync(TniApplicationWorkflowEvent workflowEvent, CancellationToken cancellationToken = default)
        { Items.Add(workflowEvent); return Task.CompletedTask; }
        public Task<bool> ExistsAsync(Guid applicationId, string eventType, string remarksContains, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.Any(x => x.ApplicationId == applicationId && x.EventType == eventType &&
                x.Remarks != null && x.Remarks.Contains(remarksContains)));
        public Task<TniApplicationWorkflowEvent?> GetLatestAsync(Guid applicationId, string eventType, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.Where(x => x.ApplicationId == applicationId && x.EventType == eventType)
                .OrderByDescending(x => x.OccurredAtUtc).FirstOrDefault());
    }
}
