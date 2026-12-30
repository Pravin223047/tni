
using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using TNI.Application.Features.Reports.Models;
using TNI.Infrastructure.Configuration;

namespace TNI.Infrastructure.Reports.Documents;

internal sealed class CorporateReportDocument : IDocument
{
    private readonly EmployeeApplicationReportData? _employee;
    private readonly HrApplicationReportData? _hr;
    private readonly TniReportBrandingOptions _branding;
    private readonly byte[] _background;
    private bool IsHr => _hr is not null;

    public CorporateReportDocument(
        EmployeeApplicationReportData data,
        TniReportBrandingOptions branding,
        byte[] background)
    {
        _employee = data ?? throw new ArgumentNullException(nameof(data));
        _branding = branding;
        _background = background ?? throw new ArgumentNullException(nameof(background));
    }

    public CorporateReportDocument(
        HrApplicationReportData data,
        TniReportBrandingOptions branding,
        byte[] background)
    {
        _hr = data ?? throw new ArgumentNullException(nameof(data));
        _branding = branding;
        _background = background ?? throw new ArgumentNullException(nameof(background));
    }

    public DocumentMetadata GetMetadata() => new()
    {
        Title = IsHr ? "Internal HR Assessment Letter" : "Employee Application Review Letter",
        Author = _branding.CompanyName,
        Subject = IsHr ? "Confidential HR review" : "Learning and Development application review"
    };

    public DocumentSettings GetSettings() => DocumentSettings.Default;

    public void Compose(IDocumentContainer container)
    {
        container.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.MarginHorizontal(42);
            page.MarginTop(116);
            page.MarginBottom(34);
            page.DefaultTextStyle(x => x.FontFamily("Lato").FontSize(9).FontColor(Colors.Grey.Darken4));
            page.Background().Image(_background).FitArea();
            page.Content().Element(Body);
            page.Footer().Element(Footer);
        });
    }

    private void Body(IContainer c)
    {
        var a = IsHr ? _hr!.Application : _employee!.Application;
        c.Column(col =>
        {
            col.Spacing(6);
            col.Item().PaddingTop(3).Element(ReportHeading);
            col.Item().Element(x => EmployeeDetails(x, a));
            if (IsHr)
            {
                HrContent(col);
            }
            else
            {
                EmployeeContent(col);
                EmployeeClosing(col);
            }
        });
    }

    private void ReportHeading(IContainer c)
    {
        c.AlignCenter()
            .Text(IsHr ? "Confidential HR Assessment Letter" : "Learning & Development Application Review Letter")
            .FontSize(11).Bold().Underline();
    }

    private void EmployeeDetails(IContainer c, ApplicationReportData a)
    {
        c.PaddingTop(10).Column(col =>
        {
            col.Spacing(1);
            col.Item().Text(DisplayValue(a.EmployeeName, "Employee")).Bold();
            AddLetterDetailRow(col, "Designation", a.Designation);
            AddLetterDetailRow(col, "Employee ID", a.EmployeeId);
            AddLetterDetailRow(col, "Location", a.Location);
            AddLetterDetailRow(col, "Date of issue", IssueDate(a.AssessedAt));
            AddLetterDetailRow(col, "Application ID", a.ApplicationNumber);
            AddLetterDetailRow(col, "Sponsorship reference number", a.SponsorshipReferenceNumber);
            AddLetterDetailRow(col, "Sponsorship approval date", a.SponsorshipApprovalDate?.ToString("dd MMM yyyy"));
            col.Item().PaddingTop(1).Text(_branding.CompanyName).Bold();
        });
    }

    private static void AddLetterDetailRow(
        ColumnDescriptor column,
        string label,
        string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return;

        column.Item().Row(row =>
        {
            row.ConstantItem(92).Text(label);
            row.RelativeItem().Text(value);
        });
    }

    private static void LabelValue(IContainer c, string label, string? value)
    {
        c.Column(column =>
        {
            column.Item().Text(label.ToUpperInvariant())
                .FontSize(7).Bold().FontColor(Colors.Grey.Darken1);
            column.Item().PaddingTop(2).Text(DisplayValue(value))
                .FontSize(9).SemiBold();
        });
    }

    private static void SectionHeading(IContainer c, string text)
    {
        c.PaddingTop(2).PaddingBottom(2).Text(text)
            .FontSize(10).Bold().FontColor(Colors.Blue.Darken3);
    }

    private static string DisplayValue(string? value, string fallback = "—") =>
        string.IsNullOrWhiteSpace(value) ? fallback : value;

    private void EmployeeClosing(ColumnDescriptor col)
    {
        col.Item().PaddingTop(7).ShowEntire().Column(closing =>
        {
            closing.Spacing(3);
            closing.Item().Text("Thank you,");
            closing.Item().Text($"For {_branding.CompanyName}").Bold();
            closing.Item().Text(_branding.DepartmentName);
            if (!string.IsNullOrWhiteSpace(_branding.AuthorizedSignatoryName))
                closing.Item().PaddingTop(3).Text(_branding.AuthorizedSignatoryName).Bold();
            if (!string.IsNullOrWhiteSpace(_branding.AuthorizedSignatoryTitle))
                closing.Item().Text(_branding.AuthorizedSignatoryTitle)
                    .FontColor(Colors.Grey.Darken1);
            if (!string.IsNullOrWhiteSpace(_branding.EmployeeClosingText))
                closing.Item().PaddingTop(4).Text(_branding.EmployeeClosingText)
                    .FontSize(8).FontColor(Colors.Grey.Darken1);
        });
    }

    private void EmployeeContent(ColumnDescriptor col)
    {
        var d = _employee!;
        var a = d.Application;
        var certification = DisplayValue(a.CertificationName, "the requested certification");

        col.Item().PaddingTop(10).Text(text =>
        {
            text.Span("Subject: ").Bold();
            text.Span($"Application assessment for {certification}").Bold();
        });
        col.Item().PaddingTop(10).Text(text =>
        {
            text.Span("Dear ");
            text.Span(DisplayValue(a.EmployeeName, "Employee")).Bold();
            text.Span(",");
        });
        col.Item().PaddingTop(8).Element(opening => EmployeeOpening(opening, d.Outcome, certification));
        col.Item().PaddingTop(6).Element(scope => EmployeeReviewScope(scope, a));
        col.Item().PaddingTop(7).AlignCenter().Text("Assessment Details").Bold().Underline();

        var noteNumber = 1;
        var reviewedDocumentCount = $"{d.DocumentsAnalyzed} {(d.DocumentsAnalyzed == 1 ? "document was" : "documents were")} reviewed";
        var followUpSummary = d.DocumentsMissing switch
        {
            0 => "No documents were identified for follow-up.",
            1 => "One document is recorded as missing or requiring follow-up.",
            _ => $"{d.DocumentsMissing} documents are recorded as missing or requiring follow-up."
        };
        AddNumberedNote(
            col,
            noteNumber++,
            "Assessment outcome",
            $"{d.Outcome}. {reviewedDocumentCount}. {followUpSummary}");

        if (d.Findings.Count == 0)
        {
            AddNumberedNote(col, noteNumber++, "Findings", "No additional findings were recorded for this assessment.");
        }
        else
        {
            foreach (var finding in d.Findings)
            {
                AddNumberedNote(col, noteNumber++, finding.Category, finding.Message);
            }
        }

        AddNumberedNote(col, noteNumber++, "Next steps", EmployeeNextSteps(d));
        if (d.Outcome == "Passed")
            AddFinancialDetailsNote(col, noteNumber, a);

        col.Item().PaddingTop(6).Text(
                "This assessment reflects the information available at the time of review. It does not replace the organization's final reimbursement authorization.")
            .FontSize(8);
        col.Item().PaddingTop(5).Text(
            "We wish you all the best and appreciate your cooperation with the Learning & Development process.");
    }

    private static void EmployeeOpening(IContainer container, string outcome, string certification)
    {
        container.Text(text =>
        {
            switch (outcome)
            {
                case "Passed":
                    text.Span("We are pleased to inform you that the assessment of your application for ");
                    text.Span(certification).Bold();
                    text.Span(" is complete and that the information reviewed meets the current assessment criteria.");
                    break;
                case "Failed":
                    text.Span("Following our review of your application for ");
                    text.Span(certification).Bold();
                    text.Span(", one or more assessment criteria are not currently met based on the information received.");
                    break;
                default:
                    text.Span("We have reviewed your application for ");
                    text.Span(certification).Bold();
                    text.Span(". Additional validation is required before a final assessment outcome can be recorded.");
                    break;
            }
        });
    }

    private static void EmployeeReviewScope(IContainer container, ApplicationReportData application)
    {
        var certificationDetails = new List<string>();
        if (!string.IsNullOrWhiteSpace(application.Provider))
            certificationDetails.Add($"provider: {application.Provider}");
        if (!string.IsNullOrWhiteSpace(application.ExamCode))
            certificationDetails.Add($"exam code: {application.ExamCode}");
        if (application.ExamDate.HasValue)
            certificationDetails.Add($"exam date: {DateValue(application.ExamDate.Value)}");

        container.Text(text =>
        {
            text.Span("With reference to your application, the review covered the supporting information for ");
            text.Span(DisplayValue(application.CertificationName, "the requested certification")).Bold();
            text.Span(".");
            if (certificationDetails.Count > 0)
                text.Span($" Certification details on record include {string.Join("; ", certificationDetails)}.");
        });
    }

    private static void AddNumberedNote(ColumnDescriptor column, int number, string label, string message)
    {
        column.Item().PaddingBottom(3).Row(row =>
        {
            row.ConstantItem(18).Text($"{number}.").Bold();
            row.RelativeItem().Text(text =>
            {
                text.Span($"{label}: ").Bold();
                text.Span(message);
            });
        });
    }

    private static void AddFinancialDetailsNote(
        ColumnDescriptor column,
        int number,
        ApplicationReportData application)
    {
        column.Item().PaddingBottom(3).Row(row =>
        {
            row.ConstantItem(18).Text($"{number}.").Bold();
            row.RelativeItem().Text(text =>
            {
                text.Span("Financial details on record: ").Bold();
                text.Span("Approved amount: ").Bold();
                text.Span(Money(application.ApprovedAmount)).Bold();
                text.Span("; amount recorded as paid: ").Bold();
                text.Span(Money(application.ActualAmountPaid)).Bold();
                text.Span(".");
            });
        });
    }

    private static string EmployeeNextSteps(EmployeeApplicationReportData data)
    {
        if (data.Outcome == "Passed")
        {
            return "Your application met the assessment criteria based on the information provided. It has been referred to the Learning & Development team for verification. The team will notify you separately when verification is complete. Please submit a reimbursement claim only after confirmation and in accordance with the applicable company process.";
        }

        if (data.Outcome == "Failed")
        {
            return "The assessment identified one or more items that do not currently meet the required criteria. Please review the findings above and submit the requested corrections or supporting documents within two days of receiving this letter. Your application can be reassessed once the updates have been received.";
        }

        var nextSteps =
            "Additional review by the Learning & Development team is required. This is not a final approval or rejection. Please wait for the team's confirmation before submitting a reimbursement claim.";
        return data.DocumentsMissing > 0
            ? nextSteps + " The assessment also indicates that documents are outstanding; please provide them within two days of receiving this letter."
            : nextSteps;
    }

    private void HrContent(ColumnDescriptor col)
    {
        var data = _hr!;
        col.Item().PaddingTop(9).Text(text =>
        {
            text.Span("Subject: ").Bold();
            text.Span($"Confidential review of application {data.Application.ApplicationNumber}").Bold();
        });
        col.Item().PaddingTop(8).Text(text =>
        {
            text.Span("Dear authorized HR reviewer, this confidential letter summarizes the assessment recorded for ");
            text.Span(DisplayValue(data.Application.EmployeeName, "the employee")).Bold();
            text.Span("'s application for ");
            text.Span(DisplayValue(data.Application.CertificationName, "the requested certification")).Bold();
            text.Span(". Review the findings alongside the application record and applicable policy.");
        });
        col.Item().PaddingTop(5).Text(
            "The assessment and policy findings below are advisory inputs only; any final decision must be made by an authorized human reviewer.");

        col.Item().PaddingTop(2)
            .BorderLeft(3)
            .BorderColor(Colors.Blue.Darken3)
            .Background(Colors.Blue.Lighten5)
            .Padding(10)
            .Column(summary =>
        {
            summary.Item().Text("REVIEW SUMMARY")
                .FontSize(8).Bold().FontColor(Colors.Blue.Darken3);
            AddSummaryRow(
                summary,
                "Policy version",
                "Current assessment policy",
                "Policy evaluation",
                data.IsWithinPolicy ? "Within assessed criteria" : "Outside assessed criteria");
            AddSummaryRow(
                summary,
                "Manual review required",
                data.RequiresManualReview ? "Yes" : "No",
                "Documents reviewed",
                $"{data.DocumentsAnalyzed}");
            AddSummaryRow(
                summary,
                "Documents requiring follow-up",
                $"{data.DocumentsMissing}",
                "Individual cost",
                Money(data.IndividualCost));
            AddSummaryRow(
                summary,
                "Retention period",
                data.RetentionPeriodMonths.HasValue
                    ? $"{data.RetentionPeriodMonths} months"
                    : "Not specified",
                "Retention assessment",
                HumanText(data.RetentionDecision));
        });

        SectionHeading(col.Item(), "Assessment findings");
        if (data.Findings.Count == 0)
        {
            col.Item().Background(Colors.Grey.Lighten4).Padding(9)
                .Text("No assessment findings were recorded.");
        }
        else
        {
            col.Item().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn(1.15f);
                    columns.RelativeColumn(1);
                    columns.RelativeColumn(4.4f);
                });
                table.Header(header =>
                {
                    header.Cell().Element(Head).Text("Category");
                    header.Cell().Element(Head).Text("Severity");
                    header.Cell().Element(Head).Text("Finding and reference");
                });
                foreach (var finding in data.Findings)
                {
                    table.Cell().Element(Cell).Text(HumanText(finding.Category));
                    table.Cell().Element(Cell).Text(HumanText(finding.Severity.ToString()));
                    table.Cell().Element(Cell).Column(details =>
                    {
                        details.Item().Text(finding.Message);
                    });
                }
            });
        }

        SectionHeading(col.Item(), "Policy rule findings");
        if (data.PolicyFindings.Count == 0)
        {
            col.Item().Background(Colors.Grey.Lighten4).Padding(9)
                .Text("No policy rule findings were recorded.");
        }
        else
        {
            col.Item().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn(1.15f);
                    columns.RelativeColumn(1.15f);
                    columns.RelativeColumn(1);
                    columns.RelativeColumn(3.7f);
                });
                table.Header(header =>
                {
                    header.Cell().Element(Head).Text("Rule");
                    header.Cell().Element(Head).Text("Code");
                    header.Cell().Element(Head).Text("Severity");
                    header.Cell().Element(Head).Text("Details");
                });
                foreach (var finding in data.PolicyFindings)
                {
                    table.Cell().Element(Cell).Text(HumanText(finding.Rule));
                    table.Cell().Element(Cell).Text(HumanText(finding.Code));
                    table.Cell().Element(Cell).Text(HumanText(finding.Severity.ToString()));
                    table.Cell().Element(Cell).Text(finding.Message);
                }
            });
        }

        col.Item().PaddingTop(3)
            .BorderLeft(3)
            .BorderColor(Colors.Orange.Darken2)
            .Background(Colors.Orange.Lighten4)
            .Padding(10)
            .Column(notice =>
        {
            notice.Item().Text("AI assessment — advisory only").Bold();
            notice.Item().PaddingTop(3).Text(data.DecisionAuthorityNotice);
        });

        col.Item().PaddingTop(2).ShowEntire()
            .Border(0.6f)
            .BorderColor(Colors.Grey.Lighten2)
            .Background(Colors.Grey.Lighten4)
            .Padding(8)
            .Column(review =>
            {
                review.Item().Text("HUMAN REVIEW RECORD")
                    .FontSize(8).Bold().FontColor(Colors.Blue.Darken3);
                review.Item().PaddingTop(5).Row(row =>
                {
                    row.RelativeItem().PaddingRight(5)
                        .Element(field => ReviewField(field, "Final decision"));
                    row.RelativeItem().PaddingHorizontal(5)
                        .Element(field => ReviewField(field, "Authorized reviewer"));
                    row.RelativeItem().PaddingLeft(5)
                        .Element(field => ReviewField(field, "Date"));
                });
                review.Item().PaddingTop(5)
                    .Element(field => ReviewField(field, "HR comments"));
            });
    }

    private static void AddSummaryRow(
        ColumnDescriptor column,
        string firstLabel,
        string? firstValue,
        string secondLabel,
        string? secondValue)
    {
        column.Item().PaddingTop(5).Row(row =>
        {
            row.RelativeItem().PaddingRight(8)
                .Element(field => LabelValue(field, firstLabel, firstValue));
            row.RelativeItem().PaddingLeft(8)
                .Element(field => LabelValue(field, secondLabel, secondValue));
        });
    }

    private static void ReviewField(IContainer c, string label)
    {
        c.Column(column =>
        {
            column.Item().Text(label.ToUpperInvariant())
                .FontSize(7).Bold().FontColor(Colors.Grey.Darken1);
            column.Item().PaddingTop(8).LineHorizontal(0.6f)
                .LineColor(Colors.Grey.Medium);
        });
    }

    private static string IssueDate(DateTime value) => DateValue(value.ToLocalTime());

    private static string DateValue(DateTime value) =>
        value.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);

    private void Footer(IContainer c)
    {
        c.PaddingTop(4).Row(r =>
        {
            r.RelativeItem().Column(x =>
            {
                x.Item().Text(_branding.FooterText).FontSize(7).FontColor(Colors.Grey.Darken1);
                if (IsHr) x.Item().Text("CONFIDENTIAL — for authorized HR recipients only.")
                    .FontSize(7).Bold().FontColor(Colors.Red.Darken2);
            });
            r.ConstantItem(65).AlignRight().Text(t =>
            {
                t.Span("Page ").FontSize(7); t.CurrentPageNumber().FontSize(7);
                t.Span(" of ").FontSize(7); t.TotalPages().FontSize(7);
            });
        });
    }

    private static IContainer Head(IContainer c) => c.Background(Colors.Blue.Darken3).Padding(5)
        .DefaultTextStyle(x => x.FontColor(Colors.White).FontSize(8).Bold());
    private static IContainer Cell(IContainer c) => c.BorderBottom(.5f).BorderColor(Colors.Grey.Lighten2)
        .PaddingVertical(5).PaddingHorizontal(6).DefaultTextStyle(x => x.FontSize(8));
    private static string Money(decimal? value) => value.HasValue
        ? $"INR {value.Value.ToString("N2", CultureInfo.GetCultureInfo("en-IN"))}"
        : "Not provided";

    private static string HumanText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "Not recorded";
        var text = value.Replace("_", " ").Trim();
        text = System.Text.RegularExpressions.Regex.Replace(text, "(?<=[a-z])(?=[A-Z])", " ");
        return char.ToUpperInvariant(text[0]) + text[1..].ToLowerInvariant();
    }
}
