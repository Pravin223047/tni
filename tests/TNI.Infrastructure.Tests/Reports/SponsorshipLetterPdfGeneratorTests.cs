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

    // Regression: the wave-header SVG (viewBox 1000x130) under the
    // default FitWidth needs ~63.8pt height at the 491pt content
    // width, conflicting with the fixed 62pt header and throwing
    // DocumentLayoutException for every letter. Cancelled and
    // long-certification variants exercise the same layout paths.
    [Theory]
    [InlineData(false, "AB-100: Agentic AI Business Solutions Architect")]
    [InlineData(true, "AB-100: Agentic AI Business Solutions Architect")]
    [InlineData(false, "Microsoft Certified: Azure Developer Associate with a very long certification name that wraps across multiple lines in the subject and body")]
    public void Generate_DoesNotThrowLayoutConflict(bool cancelled, string certificationName)
    {
        var data = new SponsorshipLetterData(
            "TNI-SPON-20270102-ABC", "TNI-TRN-20270102-XYZ",
            "Pravin Manohar Kshirsagar", "1102516", "employee@yash.com", "Trainee", "Pune-Magarpatta-DC-II", "hr@yash.com",
            "Yash", "Online", 30, "Microsoft Certification",
            certificationName, "Azure Functions",
            "Build cloud applications.", "Project requirement.",
            "Supports delivery.", "Business POC", "Cloud",
            "Beginner", "Intermediate", 5741m, 5741m, 5741m,
            "Approved.", "HR Reviewer", new DateTime(2026,11,9,0,0,0,DateTimeKind.Utc), new DateTime(2026,11,9,0,0,0,DateTimeKind.Utc), new DateTime(2027,1,8,0,0,0,DateTimeKind.Utc), cancelled, null,
            [new SponsorshipParticipant("Test Employee", "1102516",
                certificationName, "Beginner", 50000m, true)]);

        var pdf = new SponsorshipLetterPdfGenerator().Generate(data);

        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
    }
}
