using QuestPDF.Infrastructure;
using TNI.Application.Features.Training;
using TNI.Infrastructure.Reports;
using Xunit;

namespace TNI.Infrastructure.Tests.Reports;

public sealed class SponsorshipLetterPdfGeneratorTests
{
    public SponsorshipLetterPdfGeneratorTests() => QuestPDF.Settings.License = LicenseType.Community;

    [Fact]
    public void Generate_ProducesPdfLetter()
    {
        var data = new SponsorshipLetterData(
            "TNI-SPON-20270102-ABC", "TNI-TRN-20270102-XYZ",
            "Test Employee", "1102516", "employee@yash.com", "hr@yash.com",
            "Yash", "Online", 30, "Microsoft Certification",
            "Microsoft Certified: Azure Developer Associate", "Azure Functions",
            "Build cloud applications.", "Project requirement.",
            "Supports delivery.", "Business POC", "Cloud",
            "Beginner", "Intermediate", 50000m, 15000m, 50000m,
            "Approved.", "HR Reviewer", DateTime.UtcNow, DateTime.UtcNow,
            [new SponsorshipParticipant("Test Employee", "1102516",
                "Microsoft Certified: Azure Developer Associate", "Beginner", 50000m, true)]);

        var pdf = new SponsorshipLetterPdfGenerator().Generate(data);

        Assert.True(pdf.Length > 1000);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
    }
}
