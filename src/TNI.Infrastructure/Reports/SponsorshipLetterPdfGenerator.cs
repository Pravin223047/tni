using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using TNI.Application.Features.Training;

namespace TNI.Infrastructure.Reports;

/// <summary>Generates the official sponsorship approval letter as a PDF.
/// The same bytes are used for employee download and the approval email
/// attachment, so both always carry identical content.</summary>
public sealed class SponsorshipLetterPdfGenerator : ISponsorshipLetterPdfGenerator
{
    public byte[] Generate(SponsorshipLetterData d)
    {
        ArgumentNullException.ThrowIfNull(d);
        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(42);
                page.DefaultTextStyle(x => x.FontSize(10.5f).FontColor("#1e293b"));
                page.Header().Column(col =>
                {
                    col.Item().Text("YASH Technologies").FontSize(13).Bold().FontColor("#174f83");
                    col.Item().Text("TNI Intelligence — Training Sponsorship Approval Letter")
                        .FontSize(17).Bold().FontColor("#0b3a66");
                    col.Item().PaddingTop(4).LineHorizontal(2).LineColor("#2563eb");
                });
                page.Content().PaddingTop(16).Column(col =>
                {
                    col.Spacing(10);
                    col.Item().Text($"Reference: {d.SponsorshipReference}    Application ID: {d.ApplicationNumber}")
                        .SemiBold();
                    col.Item().Text($"Date of approval: {d.ApprovedAtUtc:dd MMM yyyy}    Generated: {d.GeneratedAtUtc:dd MMM yyyy HH:mm} UTC");
                    col.Item().Text($"Dear {d.EmployeeName} ({d.EmployeeId}),");
                    col.Item().Text(
                        $"We are pleased to inform you that your training application for " +
                        $"{d.CertificationName} has been approved for {d.Sponsorship} sponsorship. " +
                        $"The approved estimated cost is ₹{d.TotalEstimatedCost:N2}. " +
                        "Please complete the training/certification and then submit your reimbursement " +
                        "claim in TNI Intelligence with this sponsorship letter, completion proof, " +
                        "invoice/payment receipt and supporting documents as per policy.");
                    Section(col, "Employee and approval details", new[]
                    {
                        ("Employee", $"{d.EmployeeName} ({d.EmployeeId})"),
                        ("Sponsorship email", d.EmployeeEmail),
                        ("HR copy email", string.IsNullOrWhiteSpace(d.HrEmail) ? "Not configured" : d.HrEmail),
                        ("Approved by", d.ApprovedBy),
                        ("HR remarks", string.IsNullOrWhiteSpace(d.HrRemarks) ? "-" : d.HrRemarks)
                    });
                    Section(col, "Training details", new[]
                    {
                        ("Sponsorship", d.Sponsorship),
                        ("Mode", d.Mode),
                        ("Priority", $"{d.PriorityDays} days"),
                        ("Certification type", d.CertificationType),
                        ("Certification name", d.CertificationName),
                        ("Subtopic", d.Subtopic),
                        ("Business POC", d.BusinessPoc),
                        ("Area of improvement", d.AreaOfImprovement),
                        ("Current proficiency", d.CurrentProficiency),
                        ("Expected proficiency", d.ExpectedProficiency)
                    });
                    Section(col, "Cost details", new[]
                    {
                        ("Cost", $"₹{d.Cost:N2}"),
                        ("Cost of certification", $"₹{d.CostOfCertification:N2}"),
                        ("Approved total estimated cost", $"₹{d.TotalEstimatedCost:N2}")
                    });
                    col.Item().Text("Participants").FontSize(12).Bold().FontColor("#174f83");
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(3); c.RelativeColumn(2); c.RelativeColumn(3);
                            c.RelativeColumn(2); c.RelativeColumn(2); c.RelativeColumn(1.4f);
                        });
                        foreach (var h in new[] { "Name", "Employee ID", "Certification", "Current skill", "Cost", "Included" })
                            table.Cell().Background("#dbeafe").Padding(5).Text(h).Bold().FontSize(9);
                        foreach (var p in d.Participants)
                        {
                            Cell(table, p.Name); Cell(table, p.EmployeeId);
                            Cell(table, p.CertificationName); Cell(table, p.CurrentSkill);
                            Cell(table, $"₹{p.CostPerParticipant:N2}");
                            Cell(table, p.IsCostIncluded ? "Yes" : "No");
                        }
                    });
                    Paragraph(col, "Objective", d.Objective);
                    Paragraph(col, "Need for training", d.NeedForTraining);
                    Paragraph(col, "Business justification", d.BusinessJustification);
                    col.Item().PaddingTop(8).Text(
                        "This is a system-generated sponsorship approval letter from TNI Intelligence. " +
                        "Reimbursement remains subject to policy, document verification and final HR claim approval.");
                    col.Item().PaddingTop(10).Text("Learning & Development Team").Bold();
                    col.Item().Text("YASH Technologies").Bold();
                });
                page.Footer().AlignCenter().Text(x =>
                {
                    x.Span($"{d.SponsorshipReference} · Page ");
                    x.CurrentPageNumber();
                    x.Span(" of ");
                    x.TotalPages();
                });
            });
        }).GeneratePdf();
    }

    private static void Cell(TableDescriptor table, string value) =>
        table.Cell().BorderBottom(0.5f).BorderColor("#e2e8f0").Padding(5).Text(value).FontSize(9);

    private static void Section(ColumnDescriptor col, string title, IEnumerable<(string, string)> rows)
    {
        col.Item().Text(title).FontSize(12).Bold().FontColor("#174f83");
        foreach (var (label, value) in rows)
            col.Item().Text(x =>
            {
                x.Span($"{label}: ").SemiBold();
                x.Span(value);
            });
    }

    private static void Paragraph(ColumnDescriptor col, string title, string value)
    {
        col.Item().Text(title).FontSize(12).Bold().FontColor("#174f83");
        col.Item().Text(value);
    }
}
