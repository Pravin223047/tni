using Microsoft.Extensions.Options;
using QuestPDF.Infrastructure;
using TNI.Application.Abstractions.Reports;
using TNI.Application.Features.FinalDecisions.Models;
using TNI.Infrastructure.Configuration;
using TNI.Infrastructure.Reports;

namespace TNI.Infrastructure.Tests.Reports;

public sealed class FinalDecisionPdfGeneratorTests
{
    public FinalDecisionPdfGeneratorTests() => QuestPDF.Settings.License = LicenseType.Community;

    [Theory]
    [InlineData("Approve", "Approved")]
    [InlineData("Reject", "Rejected")]
    [InlineData("RequestInformation", "InformationRequested")]
    public async Task GenerateAsync_ShouldCreateDecisionPdf(string decisionType, string status)
    {
        var generator = new FinalDecisionPdfGenerator(Options.Create(new TniReportBrandingOptions()));
        var pdf = await generator.GenerateAsync(CreateData(decisionType, status));

        Assert.NotNull(pdf);
        Assert.True(pdf.Length > 500);
        Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(pdf, 0, 5));
    }

    [Fact]
    public async Task GenerateAsync_WhenCancelled_ShouldThrowBeforeRendering()
    {
        var generator = new FinalDecisionPdfGenerator(Options.Create(new TniReportBrandingOptions()));
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            generator.GenerateAsync(CreateData("Approve", "Approved"), cancellation.Token));
    }

    private static FinalDecisionPdfData CreateData(string decisionType, string status) => new()
    {
        DecisionType = decisionType,
        DecisionStatus = status,
        ApplicationNumber = "TNI-SAMPLE-001",
        EmployeeId = "SAMPLE-EMP-001",
        EmployeeName = "Synthetic Employee",
        EmployeeEmail = "employee@example.invalid",
        CertificationName = "Azure Developer Associate",
        Provider = "Microsoft",
        ExamCode = "AZ-204",
        Category = "Technical Certification",
        ExamDate = new DateTime(2026, 12, 10),
        Result = "Passed",
        SponsorshipApprovedAmount = 15000m,
        ApprovalReference = "SAMPLE-REF-001",
        ApprovalDate = new DateTime(2026, 11, 1),
        OriginalExamFee = 12000m,
        DiscountAmount = 500m,
        TaxAmount = 1800m,
        ActualAmountPaid = 13300m,
        HrApprovedAmount = decisionType == "Approve" ? 12000m : null,
        ReviewerComments = "Synthetic decision remarks for PDF layout testing.",
        ReviewedAt = new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc),
        ApplicationCreatedAt = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc),
        Timeline = [new("Submitted", null, "Submitted", "Application received", new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc))]
    };
}
