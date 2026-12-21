using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using TNI.Application.Features.Reports.Models;
using TNI.Infrastructure.Configuration;

namespace TNI.Infrastructure.Reports.Documents;

/// <summary>
/// Shared A4 corporate-letter layout. Employee and HR content are composed
/// from different DTO types so HR-only fields cannot accidentally appear in
/// the employee document.
/// </summary>
internal sealed class CorporateReportDocument : IDocument
{
    private readonly EmployeeApplicationReportData? _employee;
    private readonly HrApplicationReportData? _hr;
    private readonly TniReportBrandingOptions _branding;
    private readonly bool _isHr;

    public CorporateReportDocument(
        EmployeeApplicationReportData data,
        TniReportBrandingOptions branding)
    {
        _employee = data ?? throw new ArgumentNullException(nameof(data));
        _branding = branding ?? throw new ArgumentNullException(nameof(branding));
    }

    public CorporateReportDocument(
        HrApplicationReportData data,
        TniReportBrandingOptions branding)
    {
        _hr = data ?? throw new ArgumentNullException(nameof(data));
        _branding = branding ?? throw new ArgumentNullException(nameof(branding));
        _isHr = true;
    }

    public DocumentMetadata GetMetadata() => new()
    {
        Title = _isHr
            ? "Internal HR Assessment Report"
            : "Employee Assessment Report",
        Author = _branding.OrganizationName,
        Subject = _isHr
            ? "Confidential internal assessment"
            : "Employee application assessment"
    };

    public DocumentSettings GetSettings() => DocumentSettings.Default;

    public void Compose(IDocumentContainer container)
    {
        container.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.MarginHorizontal(42);
            page.MarginTop(28);
            page.MarginBottom(34);
            page.DefaultTextStyle(style =>
                style.FontFamily("Arial").FontSize(9).FontColor(Colors.Grey.Darken4));

            page.Header().Element(ComposeHeader);
            page.Content().PaddingTop(18).Element(ComposeBody);
            page.Footer().Element(ComposeFooter);
        });
    }

    private void ComposeHeader(IContainer container)
    {
        container.Column(column =>
        {
            column.Item().Row(row =>
            {
                row.RelativeItem().Column(left =>
                {
                    left.Item().Text(_branding.OrganizationName)
                        .FontSize(17).Bold().FontColor(Colors.Blue.Darken3);
                    left.Item().Text(_branding.DepartmentName)
                        .FontSize(8).FontColor(Colors.Grey.Darken1);
                });

                row.ConstantItem(145).AlignRight().AlignMiddle()
                    .Text(_isHr ? "INTERNAL HR REPORT" : "EMPLOYEE REPORT")
                    .FontSize(8).Bold().FontColor(Colors.Blue.Darken3);
            });

            column.Item().PaddingTop(9).Height(3)
                .Background(Colors.Blue.Darken3);

            column.Item().PaddingTop(10)
                .Text(_isHr ? "Confidential — HR use only" : "Assessment communication")
                .FontSize(8).Italic().FontColor(Colors.Grey.Darken1);
        });
    }

    private void ComposeBody(IContainer container)
    {
        var application = _isHr ? _hr!.Application : _employee!.Application;

        container.Column(column =>
        {
            column.Spacing(10);

            column.Item().AlignCenter()
                .Text(_isHr
                    ? "Application Assessment — HR Review"
                    : "Application Assessment Letter")
                .FontSize(13).Bold().Underline();

            column.Item().Element(c => ComposeEmployeeDetails(c, application));

            column.Item().Text(text =>
            {
                text.Span("Subject: ").Bold();
                text.Span(_isHr
                    ? $"Internal assessment review — {application.ApplicationNumber}"
                    : $"Assessment update — {application.CertificationName}");
            });

            column.Item().Text($"Dear {application.EmployeeName},");

            if (_isHr)
            {
                ComposeHrContent(column);
            }
            else
            {
                ComposeEmployeeContent(column);
            }

            column.Item().PaddingTop(8).Text("Thank you,");
            column.Item().Text(_branding.OrganizationName).Bold();
            column.Item().Text(_branding.AuthorizedSignatoryName).Bold();
            column.Item().Text(_branding.AuthorizedSignatoryTitle)
                .FontColor(Colors.Grey.Darken1);
        });
    }

    private static void ComposeEmployeeDetails(
        IContainer container,
        ApplicationReportData application)
    {
        container.Border(1).BorderColor(Colors.Grey.Lighten2)
            .Padding(9).Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn(1);
                    columns.RelativeColumn(2);
                    columns.RelativeColumn(1);
                    columns.RelativeColumn(2);
                });

                DetailCell(table, "Employee", application.EmployeeName);
                DetailCell(table, "Employee ID", application.EmployeeId);
                DetailCell(table, "Application", application.ApplicationNumber);
                DetailCell(table, "Issue date", DateTime.UtcNow.ToString("dd MMM yyyy"));
                DetailCell(table, "Certification", application.CertificationName);
                DetailCell(table, "Provider", application.Provider);
                DetailCell(table, "Exam code", application.ExamCode);
                DetailCell(table, "Exam date", application.ExamDate?.ToString("dd MMM yyyy") ?? "Not provided");
            });
    }

    private static void DetailCell(
        TableDescriptor table,
        string label,
        string value)
    {
        table.Cell().PaddingVertical(3).Text(label)
            .FontSize(8).Bold().FontColor(Colors.Grey.Darken1);
        table.Cell().ColumnSpan(1).PaddingVertical(3).Text(value);
    }

    private void ComposeEmployeeContent(ColumnDescriptor column)
    {
        var data = _employee!;

        column.Item().Text(
            "Your application assessment has been completed using the information and supporting documents submitted with your application.");

        column.Item().Background(
                data.IsWithinPolicy ? Colors.Green.Lighten5 : Colors.Orange.Lighten5)
            .Padding(9).Column(summary =>
            {
                summary.Item().Text("Assessment summary").Bold();
                summary.Item().Text(data.IsWithinPolicy
                    ? "The assessment indicates that the application is within the evaluated policy criteria."
                    : "The assessment identified items that may require further review.");
                summary.Item().Text(
                    $"Documents reviewed: {data.DocumentsAnalyzed}    " +
                    $"Items requiring submission: {data.DocumentsMissing}");
            });

        if (data.Application.ApprovedAmount.HasValue ||
            data.Application.ActualAmountPaid.HasValue)
        {
            column.Item().Text("Application financial details").Bold();
            column.Item().Text(
                $"Approved amount: {FormatAmount(data.Application.ApprovedAmount)}");
            column.Item().Text(
                $"Actual amount paid: {FormatAmount(data.Application.ActualAmountPaid)}");
        }

        if (data.Findings.Count > 0)
        {
            column.Item().Text("Assessment findings").Bold();
            column.Item().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn(1);
                    columns.RelativeColumn(3);
                });

                table.Header(header =>
                {
                    header.Cell().Element(HeaderCell).Text("Area");
                    header.Cell().Element(HeaderCell).Text("Details");
                });

                foreach (var finding in data.Findings)
                {
                    table.Cell().Element(BodyCell).Text(finding.Category);
                    table.Cell().Element(BodyCell).Text(finding.Message);
                }
            });
        }

        column.Item().Text("Next steps").Bold();
        column.Item().Text(data.DocumentsMissing > 0
            ? "Please review the items listed above and provide the requested supporting information through the TNI application process. The application may be reviewed again after resubmission."
            : "Please retain this communication for your records. If additional information is required, the Learning & Development team will contact you.");

        column.Item().Text(_branding.EmployeeClosingText);
    }

    private void ComposeHrContent(ColumnDescriptor column)
    {
        var data = _hr!;

        column.Item().Text(
            "This internal report presents the persisted assessment snapshot for review by an authorized HR reviewer.");

        column.Item().Background(Colors.Blue.Lighten5).Padding(9).Column(summary =>
        {
            summary.Item().Text("Assessment summary").Bold();
            summary.Item().Text(
                $"Policy version: {data.PolicyVersion}");
            summary.Item().Text(
                $"Policy evaluation: {(data.IsWithinPolicy ? "Within evaluated criteria" : "Outside evaluated criteria")}");
            summary.Item().Text(
                $"Manual review required: {(data.RequiresManualReview ? "Yes" : "No")}");
            summary.Item().Text(
                $"Documents analyzed: {data.DocumentsAnalyzed}; missing: {data.DocumentsMissing}");
            summary.Item().Text(
                $"Individual cost: {FormatAmount(data.IndividualCost)}");
            summary.Item().Text(
                $"Retention period: {(data.RetentionPeriodMonths.HasValue ? $"{data.RetentionPeriodMonths} months" : "Not specified")}");
            if (!string.IsNullOrWhiteSpace(data.RetentionDecision))
                summary.Item().Text($"Retention assessment: {data.RetentionDecision}");
        });

        column.Item().Text("Detailed assessment findings").Bold();
        if (data.Findings.Count == 0)
        {
            column.Item().Text("No assessment findings were recorded.");
        }
        else
        {
            column.Item().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn(1.1f);
                    columns.RelativeColumn(1);
                    columns.RelativeColumn(3);
                    columns.RelativeColumn(1.1f);
                });

                table.Header(header =>
                {
                    header.Cell().Element(HeaderCell).Text("Category");
                    header.Cell().Element(HeaderCell).Text("Severity");
                    header.Cell().Element(HeaderCell).Text("Finding");
                    header.Cell().Element(HeaderCell).Text("Reference");
                });

                foreach (var finding in data.Findings)
                {
                    table.Cell().Element(BodyCell).Text(finding.Category);
                    table.Cell().Element(BodyCell).Text(finding.Severity.ToString());
                    table.Cell().Element(BodyCell).Text(finding.Message);
                    table.Cell().Element(BodyCell).Text(
                        finding.DocumentId?.ToString() ?? "—");
                }
            });
        }

        column.Item().Text("Policy rule findings").Bold();
        if (data.PolicyFindings.Count == 0)
        {
            column.Item().Text("No policy-rule findings were recorded.");
        }
        else
        {
            column.Item().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn(1.2f);
                    columns.RelativeColumn(1.3f);
                    columns.RelativeColumn(1);
                    columns.RelativeColumn(3);
                });

                table.Header(header =>
                {
                    header.Cell().Element(HeaderCell).Text("Rule");
                    header.Cell().Element(HeaderCell).Text("Code");
                    header.Cell().Element(HeaderCell).Text("Severity");
                    header.Cell().Element(HeaderCell).Text("Details");
                });

                foreach (var finding in data.PolicyFindings)
                {
                    table.Cell().Element(BodyCell).Text(finding.Rule);
                    table.Cell().Element(BodyCell).Text(finding.Code);
                    table.Cell().Element(BodyCell).Text(finding.Severity.ToString());
                    table.Cell().Element(BodyCell).Text(finding.Message);
                }
            });
        }

        column.Item().Background(Colors.Orange.Lighten4).Padding(10).Column(notice =>
        {
            notice.Item().Text("AI assessment — advisory only").Bold();
            notice.Item().Text(data.DecisionAuthorityNotice);
        });

        column.Item().Text("HR review and decision").Bold();
        column.Item().Text(
            "Final decision: ______________________________________________");
        column.Item().Text(
            "Reviewed by: __________________________  Date: ______________");
        column.Item().Text(
            "HR comments: __________________________________________________");
    }

    private void ComposeFooter(IContainer container)
    {
        container.BorderTop(1).BorderColor(Colors.Grey.Lighten2)
            .PaddingTop(6).Row(row =>
            {
                row.RelativeItem().Column(left =>
                {
                    left.Item().Text(_branding.FooterText)
                        .FontSize(7).FontColor(Colors.Grey.Darken1);
                    if (_isHr)
                    {
                        left.Item().Text("CONFIDENTIAL — for authorized HR recipients only.")
                            .FontSize(7).Bold().FontColor(Colors.Red.Darken2);
                    }
                });

                row.ConstantItem(65).AlignRight().Text(text =>
                {
                    text.Span("Page ").FontSize(7);
                    text.CurrentPageNumber().FontSize(7);
                    text.Span(" of ").FontSize(7);
                    text.TotalPages().FontSize(7);
                });
            });
    }

    private static IContainer HeaderCell(IContainer container) =>
        container.Background(Colors.Blue.Darken3)
            .Padding(5)
            .DefaultTextStyle(style => style
                .FontColor(Colors.White)
                .FontSize(8)
                .Bold());

    private static IContainer BodyCell(IContainer container) =>
        container.BorderBottom(0.5f)
            .BorderColor(Colors.Grey.Lighten2)
            .Padding(5)
            .DefaultTextStyle(style => style.FontSize(8));

    private static string FormatAmount(decimal? amount) =>
        amount.HasValue ? $"INR {amount.Value:N2}" : "Not provided";
}
