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
            "Pravin Manohar Kshirsagar", "1102516", "employee@yash.com", "Trainee", "Pune-Magarpatta-DC-II", "hr@yash.com",
            "Yash", "Online", 30, "Microsoft Certification",
            "AB-100: Agentic AI Business Solutions Architect", "Azure Functions",
            "Build cloud applications.", "Project requirement.",
            "Supports delivery.", "Business POC", "Cloud",
            "Beginner", "Intermediate", 5741m, 5741m, 5741m,
            "Approved.", "HR Reviewer", new DateTime(2026,11,9,0,0,0,DateTimeKind.Utc), new DateTime(2026,11,9,0,0,0,DateTimeKind.Utc), new DateTime(2027,1,8,0,0,0,DateTimeKind.Utc), false, null,
            [new SponsorshipParticipant("Test Employee", "1102516",
                "Microsoft Certified: Azure Developer Associate", "Beginner", 50000m, true)]);

        var pdf = new SponsorshipLetterPdfGenerator().Generate(data);

        Assert.True(pdf.Length > 1000);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
    }
}
