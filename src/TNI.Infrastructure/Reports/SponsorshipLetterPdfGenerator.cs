using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using TNI.Application.Features.Training;

namespace TNI.Infrastructure.Reports;

/// <summary>
/// Generates the Learning &amp; Development Sponsorship Letter in the exact
/// reference format supplied by Beyond: YASH wave header, underlined
/// title, employee/designation/ID/location/date block, subject, sponsored
/// INR amount plus taxes, the seven terms (email acknowledgement, 60-day
/// activity, six-month service, recovery, re-appear, active-letter claim
/// annexure, knowledge-sharing session), and signature/stamp. The same
/// bytes are used for download and the approval email attachment.
/// </summary>
public sealed class SponsorshipLetterPdfGenerator : ISponsorshipLetterPdfGenerator
{
    public byte[] Generate(SponsorshipLetterData d)
    {
        ArgumentNullException.ThrowIfNull(d);
        var logo = PdfAssets.YashLogo();
        var background = PdfAssets.Background();
        // YASH logo stands in as the signature until Admin uploads one.
        var signature = d.SignatureBytes is { Length: > 0 } ? d.SignatureBytes : logo;
        var issueDate = d.GeneratedAtUtc.ToUniversalTime();
        var amount = d.TotalEstimatedCost == decimal.Truncate(d.TotalEstimatedCost)
            ? d.TotalEstimatedCost.ToString("N0", CultureInfo.InvariantCulture)
            : d.TotalEstimatedCost.ToString("N2", CultureInfo.InvariantCulture);
        var mode = string.IsNullOrWhiteSpace(d.Mode) ? "online" : d.Mode.Trim().ToLowerInvariant();

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.MarginHorizontal(52);
                page.MarginTop(34);
                page.MarginBottom(30);
                page.DefaultTextStyle(x => x.FontSize(10).LineHeight(1.28f).FontColor(Colors.Black));
                // Same provided PDF background image as every other PDF.
                page.Background().Image(background).FitArea();

                page.Content().Column(col =>
                {
                    col.Spacing(7);
                    // No drawn header here: the provided PDF background
                    // image already carries the YASH wave header and
                    // logo. Drawing a second header on top duplicated
                    // and overlapped it (Beyond's screenshots), so the
                    // letter content simply starts below the background
                    // header band.
                    col.Item().PaddingTop(74).AlignCenter().Text("Learning & Development Sponsorship Letter")
                        .FontSize(11).Bold().Underline();
                    col.Item().PaddingTop(8).Column(block =>
                    {
                        block.Item().Text(d.EmployeeName).Bold();
                        Pair(block, "Designation", ValueOrDash(d.Designation));
                        Pair(block, "Employee ID", d.EmployeeId);
                        Pair(block, "Location", ValueOrDash(d.Location));
                        Pair(block, "Date of Issue", issueDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
                        block.Item().Text("YASH Technologies Private Limited");
                    });
                    col.Item().PaddingTop(8).Text(x =>
                    {
                        x.Span("Subject: ").Bold();
                        x.Span($"Sponsorship Letter for {d.CertificationName} Certification");
                    });
                    col.Item().PaddingTop(6).Text($"Dear {d.EmployeeName},");
                    col.Item().Text(
                        $"We are pleased to inform you that you have been selected for the {d.CertificationName} Certification " +
                        $"to be held {mode}.");
                    col.Item().Text(
                        $"With reference to the above; we are pleased to sponsor INR {amount} + Taxes and hence, upon successful " +
                        "completion of said certification; We expect you to contribute for organizational growth and development " +
                        "of team in terms of knowledge and skills acquired.");
                    col.Item().AlignCenter().Text("Terms and Conditions:").Bold();
                    Term(col, 1, "Firstly, acknowledge this Mail of Sponsorship attached with the stated terms and conditions.");
                    Term(col, 2, "This Sponsorship Letter is Active only for 60 days from the date of issue");
                    Term(col, 3, "Upon successful completion of said certification; We expect you to serve the organization for a minimum period of 06 months from the date of the Certification failing which organization reserve the right to recover the cost of Certification and all associated cost relevant thereof out of your full and final settlement.");
                    Term(col, 4, "In case, all your attempts provisioned result unsuccessful, organization reserves to recover the cost of certification and all associated cost relevant thereof out of your full and final settlement.");
                    Term(col, 5, "You may re-appear on your own cost and upon successful completion; certification cost can be claimed towards reimbursements. In this situation, above mentioned point 03, shall remain applicable.");
                    Term(col, 6, "In-case of reimbursement Active Sponsorship Letter must be submitted in the claim annexure file.");
                    Term(col, 7, "As part of our knowledge-sharing initiative, you may be requested to prepare and deliver a learning session for employees following the successful completion of your training or certification.");
                    col.Item().Text("We wish you all the best and look forward to your continued support and contribution towards mutually beneficial growth.");
                    col.Item().PaddingTop(12).Text("Thanking you,");
                    col.Item().Text("For YASH Technologies Pvt. Ltd.");
                    col.Item().PaddingTop(4).Row(row =>
                    {
                        // Signature-sized, aspect preserved: FitArea in
                        // a wide 170x58 box stretched the YASH logo
                        // signature huge and clipped at the left edge.
                        // Height-led scaling keeps any signature image
                        // (logo now, uploaded sign later) clean.
                        row.ConstantItem(150).Height(48).AlignLeft().AlignMiddle()
                            .MaxWidth(150).MaxHeight(48).Image(signature).FitArea();
                        row.ConstantItem(24);
                        row.ConstantItem(80).Height(80).AlignMiddle().Element(Stamp);
                        if (d.IsCancelled)
                            row.RelativeItem().AlignRight().AlignMiddle()
                                .Border(2).BorderColor(Colors.Red.Darken2).Padding(6)
                                .Text("CANCELLED").FontSize(15).Bold().FontColor(Colors.Red.Darken2);
                    });
                    col.Item().AlignRight().Text(d.SponsorshipReference)
                        .FontSize(7).FontColor(Colors.Grey.Darken1);
                });
            });
        }).GeneratePdf();
    }

    private static void Pair(ColumnDescriptor col, string label, string value) =>
        col.Item().Row(row =>
        {
            row.ConstantItem(92).Text(label);
            row.RelativeItem().Text(value);
        });

    private static void Term(ColumnDescriptor col, int number, string text) =>
        col.Item().PaddingLeft(18).Row(row =>
        {
            row.ConstantItem(24).Text($"{number}.");
            row.RelativeItem().Text(text);
        });

    private static void Stamp(IContainer container) =>
        // Round company stamp beside the signature (80x80, radius =
        // half the side). The previous 92x72 oval looked stretched
        // and empty next to the signature.
        container.Width(80).Height(80).Border(1.6f).BorderColor("#334e8f").CornerRadius(40)
            .Padding(6).AlignCenter().AlignMiddle().Column(col =>
            {
                col.Item().AlignCenter().Text("YASH").FontSize(7).Bold().FontColor("#334e8f");
                col.Item().AlignCenter().Text("TECHNOLOGIES").FontSize(6).Bold().FontColor("#334e8f");
                col.Item().AlignCenter().Text("PRIVATE LIMITED").FontSize(6).Bold().FontColor("#334e8f");
            });

    private static string ValueOrDash(string value) =>
        string.IsNullOrWhiteSpace(value) ? "-" : value.Trim();

}
