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
        var logo = LoadLogo();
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

                page.Content().Column(col =>
                {
                    col.Spacing(7);
                    col.Item().Height(62).Layers(layers =>
                    {
                        // FitArea is required: the SVG viewBox ratio
                        // (1000x130) at the 491pt content width needs
                        // ~63.8pt height under the default FitWidth,
                        // which conflicts with the fixed 62pt header
                        // and throws DocumentLayoutException. The SVG
                        // already declares preserveAspectRatio="none",
                        // so stretching it to the header box is intended.
                        layers.PrimaryLayer().Svg(WaveHeaderSvg).FitArea();
                        if (logo is { Length: > 0 })
                            // Logo aspect is 320x191: at width 60 it is
                            // ~36pt tall, so padding-top 14 keeps the
                            // whole logo inside the 62pt header (the
                            // previous 24 + ~43 at width 72 overflowed
                            // the header and the logo was clipped).
                            layers.Layer().AlignRight().PaddingRight(18).PaddingTop(14)
                                .Width(60).Image(logo).FitWidth();
                    });
                    col.Item().AlignCenter().Text("Learning & Development Sponsorship Letter")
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
                        row.ConstantItem(170).Height(58).AlignLeft().AlignMiddle().Element(signature =>
                        {
                            if (d.SignatureBytes is { Length: > 0 })
                                signature.Image(d.SignatureBytes).FitArea();
                        });
                        row.ConstantItem(92).Height(72).Element(Stamp);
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

    private const string WaveHeaderSvg = """
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1000 130" preserveAspectRatio="none">
          <rect width="1000" height="130" fill="#ffffff"/>
          <path d="M0,18 C180,0 300,72 500,58 C700,44 820,4 1000,28 L1000,0 L0,0 Z" fill="#7db8dd"/>
          <path d="M0,42 C170,8 330,96 540,76 C730,58 850,18 1000,52 L1000,0 L0,0 Z" fill="#1673b8"/>
          <path d="M0,70 C190,30 360,112 580,88 C760,68 880,42 1000,74 L1000,0 L0,0 Z" fill="#0b4f86" opacity="0.88"/>
          <path d="M0,54 C220,18 390,92 620,66 C790,47 900,34 1000,58 L1000,38 C880,16 760,34 610,50 C390,72 210,8 0,34 Z" fill="#c43b32"/>
          <circle cx="150" cy="104" r="24" fill="#9fc9e4" opacity="0.55"/>
          <circle cx="205" cy="112" r="14" fill="#d7a49d" opacity="0.55"/>
        </svg>
        """;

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
        container.Border(1.6f).BorderColor("#334e8f").CornerRadius(46)
            .Padding(8).AlignCenter().AlignMiddle().Column(col =>
            {
                col.Item().AlignCenter().Text("YASH TECHNOLOGIES").FontSize(6.5f).Bold().FontColor("#334e8f");
                col.Item().AlignCenter().Text("PRIVATE LIMITED").FontSize(6.5f).Bold().FontColor("#334e8f");
            });

    private static string ValueOrDash(string value) =>
        string.IsNullOrWhiteSpace(value) ? "-" : value.Trim();

    private static byte[]? LoadLogo()
    {
        using var stream = typeof(SponsorshipLetterPdfGenerator).Assembly
            .GetManifestResourceStream("TNI.Infrastructure.Assets.yash-logo.webp");
        if (stream is null) return null;
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}
