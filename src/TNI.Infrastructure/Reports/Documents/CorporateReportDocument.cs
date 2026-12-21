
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
    private readonly byte[]? _logo;
    private bool IsHr => _hr is not null;

    public CorporateReportDocument(EmployeeApplicationReportData data, TniReportBrandingOptions branding, byte[]? logo)
    { _employee = data ?? throw new ArgumentNullException(nameof(data)); _branding = branding; _logo = logo; }

    public CorporateReportDocument(HrApplicationReportData data, TniReportBrandingOptions branding, byte[]? logo)
    { _hr = data ?? throw new ArgumentNullException(nameof(data)); _branding = branding; _logo = logo; }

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
            page.MarginHorizontal(43);
            page.MarginTop(22);
            page.MarginBottom(32);
            page.DefaultTextStyle(x => x.FontFamily("Lato").FontSize(9).FontColor(Colors.Grey.Darken4));
            page.Header().Element(Header);
            page.Content().PaddingTop(10).Element(Body);
            page.Footer().Element(Footer);
        });
    }

    private void Header(IContainer c)
    {
        c.Column(col =>
        {
            col.Item().Height(57).Row(row =>
            {
                row.RelativeItem().AlignCenter();
                row.RelativeItem(2).AlignCenter().Column(center =>
                {
                    center.Item().AlignCenter().Text(_branding.OrganizationName)
                        .FontSize(19).Bold().FontColor(Colors.Blue.Darken3);
                    center.Item().AlignCenter().Text(_branding.DepartmentName)
                        .FontSize(9).FontColor(Colors.Grey.Darken1);
                });
                row.RelativeItem().AlignRight().AlignMiddle().Element(logo =>
                {
                    if (_logo is { Length: > 0 })
                        logo.Width(112).Height(54).AlignRight().Image(_logo).FitArea();
                });
            });
            col.Item().PaddingTop(4).Height(2.5f).Background(Colors.Blue.Darken3);
            col.Item().PaddingTop(4).AlignRight()
                .Text(IsHr ? "CONFIDENTIAL — INTERNAL HR COMMUNICATION" : "LEARNING & DEVELOPMENT")
                .FontSize(7).Bold().FontColor(Colors.Blue.Darken3);
        });
    }

    private void Body(IContainer c)
    {
        var a = IsHr ? _hr!.Application : _employee!.Application;
        c.Column(col =>
        {
            col.Spacing(IsHr ? 5 : 7);
            col.Item().AlignCenter().Text(IsHr ? "Application Review — HR Letter" : "Learning & Development Application Review")
                .FontSize(13).Bold().Underline();
            col.Item().Element(x => EmployeeDetails(x, a));
            col.Item().Text(t =>
            {
                t.Span("Subject: ").Bold();
                t.Span(IsHr ? $"Internal review — {a.ApplicationNumber}" : $"{_employee!.Outcome} — Application Review");
                if (!IsHr && !string.IsNullOrWhiteSpace(a.CertificationName))
                    t.Span($" | {a.CertificationName}");
            });
            col.Item().Text($"Dear {a.EmployeeName},");
            if (IsHr) HrContent(col); else EmployeeContent(col);
            col.Item().PaddingTop(IsHr ? 3 : 8).ShowEntire().Column(closing =>
            {
                closing.Spacing(2);
                closing.Item().Text("Thanking you,");
                closing.Item().Text(_branding.DepartmentName).Bold();
                closing.Item().Text(_branding.CompanyName).Bold();
                if (!string.IsNullOrWhiteSpace(_branding.AuthorizedSignatoryName))
                    closing.Item().PaddingTop(3).Text(_branding.AuthorizedSignatoryName).Bold();
                if (!string.IsNullOrWhiteSpace(_branding.AuthorizedSignatoryTitle))
                    closing.Item().Text(_branding.AuthorizedSignatoryTitle).FontColor(Colors.Grey.Darken1);
            });
        });
    }

    private void EmployeeDetails(IContainer c, ApplicationReportData a)
    {
        c.Column(col =>
        {
            col.Item().Text(a.EmployeeName).Bold().FontSize(10);
            Detail(col, "Designation", a.Designation);
            Detail(col, "Employee ID", a.EmployeeId);
            Detail(col, "Location", a.Location);
            Detail(col, "Date of Issue", a.AssessedAt.ToLocalTime().ToString("dd/MM/yyyy"));
            col.Item().Text(_branding.CompanyName);
            col.Item().PaddingTop(3).LineHorizontal(0.5f).LineColor(Colors.Grey.Lighten2);
            col.Item().PaddingTop(3).Text(t =>
            {
                t.Span("Application: ").Bold(); t.Span(a.ApplicationNumber);
                t.Span("     Certification: ").Bold(); t.Span(a.CertificationName);
            });
        });
    }

    private static void Detail(ColumnDescriptor c, string label, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
            c.Item().Text(t => { t.Span(label + ": ").Bold(); t.Span(value); });
    }

    private void EmployeeContent(ColumnDescriptor col)
    {
        var d = _employee!;
        var a = d.Application;
        col.Item().Text($"We are writing to provide an update on the review of your application for {a.CertificationName}. The Learning & Development team has reviewed the information and supporting documents submitted with your application. The assessment outcome and the observations recorded during the review are provided below for your reference.");
        col.Item().Background(d.Outcome == "Passed" ? Colors.Green.Lighten5 :
                d.Outcome == "Failed" ? Colors.Red.Lighten5 : Colors.Orange.Lighten5)
            .Padding(9).Column(box =>
            {
                box.Item().Text($"Assessment status: {d.Outcome}").Bold().FontSize(11);
                box.Item().Text($"Documents reviewed: {d.DocumentsAnalyzed} | Documents requiring submission: {d.DocumentsMissing}");
            });

        if (d.Outcome == "Passed")
        {
            col.Item().Text($"The information and documents submitted with your application have met the evaluated assessment criteria. Your application details have been forwarded to the Learning & Development team for the next stage of verification. Once the team completes its confirmation, you will receive a separate email notification. You may then submit your reimbursement claim in accordance with the applicable company process. The amount approved for this application is {Money(a.ApprovedAmount)} and the actual amount paid recorded is {Money(a.ActualAmountPaid)}.");
        }
        else if (d.Outcome == "Failed")
        {
            col.Item().Text("The review identified one or more items that do not currently meet the required assessment criteria. Please refer to the findings below for the reason(s), including any missing or inconsistent information. Update the application details and upload the corrected or missing supporting documents within 2 days of receiving this communication. The application can be reviewed again after the required updates have been submitted.");
        }
        else
        {
            col.Item().Text("The initial assessment has identified information that requires additional review by the Learning & Development team. This status is not a final approval or rejection. The team will review the outstanding points and contact you if clarification or further documents are required. Please wait for the team's confirmation before proceeding with a reimbursement claim.");
        }

        col.Item().Text("Assessment findings").Bold().FontSize(10);
        if (d.Findings.Count == 0) col.Item().Text("No employee-facing findings were recorded.");
        else
        {
            foreach (var f in d.Findings)
                col.Item().PaddingBottom(3).Column(x =>
                {
                    x.Item().Text(f.Category).Bold();
                    x.Item().Text(f.Message);
                });
        }
        col.Item().Text(d.DocumentsMissing > 0
            ? "Required next step: Please update the application and provide the missing information within 2 days."
            : "Please retain this letter for your records. Any subsequent reimbursement remains subject to the Learning & Development team's confirmation and the applicable company process.");
        col.Item().Text(_branding.EmployeeClosingText);
        col.Item().Text("This assessment communication is based on the information available at the time of review. It does not replace the organization's final reimbursement authorization.");
    }

    private void HrContent(ColumnDescriptor col)
    {
        var d = _hr!;
        col.Item().Text("This internal letter records the assessment snapshot for review by an authorized HR reviewer. The findings below are intended to support a consistent human review and must be considered alongside the application record and applicable policy.");
        col.Item().Background(Colors.Blue.Lighten5).Padding(7).Column(box =>
        {
            box.Item().Text("Assessment summary").Bold();
            box.Item().Text($"Policy version: {d.PolicyVersion}");
            box.Item().Text($"Policy evaluation: {(d.IsWithinPolicy ? "Within evaluated criteria" : "Outside evaluated criteria")}");
            box.Item().Text($"Manual review required: {(d.RequiresManualReview ? "Yes" : "No")}");
            box.Item().Text($"Documents analyzed: {d.DocumentsAnalyzed}; missing: {d.DocumentsMissing}");
            box.Item().Text($"Individual cost: {Money(d.IndividualCost)}");
            box.Item().Text($"Retention period: {(d.RetentionPeriodMonths.HasValue ? $"{d.RetentionPeriodMonths} months" : "Not specified")}");
            if (!string.IsNullOrWhiteSpace(d.RetentionDecision)) box.Item().Text($"Retention assessment: {d.RetentionDecision}");
        });
        col.Item().Text("Detailed assessment findings").Bold();
        if (d.Findings.Count == 0) col.Item().Text("No assessment findings were recorded.");
        else col.Item().Table(t =>
        {
            t.ColumnsDefinition(x => { x.RelativeColumn(1); x.RelativeColumn(1); x.RelativeColumn(3); x.RelativeColumn(1.2f); });
            t.Header(h => { h.Cell().Element(Head).Text("Category"); h.Cell().Element(Head).Text("Severity"); h.Cell().Element(Head).Text("Finding"); h.Cell().Element(Head).Text("Reference"); });
            foreach (var f in d.Findings)
            {
                t.Cell().Element(Cell).Text(f.Category);
                t.Cell().Element(Cell).Text(f.Severity.ToString());
                t.Cell().Element(Cell).Text(f.Message);
                t.Cell().Element(Cell).Text(f.DocumentId?.ToString() ?? "—");
            }
        });
        col.Item().Text("Policy rule findings").Bold();
        if (d.PolicyFindings.Count == 0) col.Item().Text("No policy-rule findings were recorded.");
        else col.Item().Table(t =>
        {
            t.ColumnsDefinition(x => { x.RelativeColumn(1.2f); x.RelativeColumn(1.2f); x.RelativeColumn(1); x.RelativeColumn(3); });
            t.Header(h => { h.Cell().Element(Head).Text("Rule"); h.Cell().Element(Head).Text("Code"); h.Cell().Element(Head).Text("Severity"); h.Cell().Element(Head).Text("Details"); });
            foreach (var f in d.PolicyFindings)
            {
                t.Cell().Element(Cell).Text(f.Rule); t.Cell().Element(Cell).Text(f.Code);
                t.Cell().Element(Cell).Text(f.Severity.ToString()); t.Cell().Element(Cell).Text(f.Message);
            }
        });
        col.Item().Background(Colors.Orange.Lighten4).Padding(9).Column(n =>
        {
            n.Item().Text("AI assessment — advisory only").Bold();
            n.Item().Text(d.DecisionAuthorityNotice);
        });
        col.Item().PaddingTop(2).Text("HR review and decision").Bold();
        col.Item().Text("Final decision: __________________________________________");
        col.Item().Text("Reviewed by: _________________________  Date: _____________");
        col.Item().Text("HR comments: _______________________________________________");
    }

    private void Footer(IContainer c)
    {
        c.BorderTop(1).BorderColor(Colors.Grey.Lighten2).PaddingTop(5).Row(r =>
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
        .PaddingVertical(3).PaddingHorizontal(4).DefaultTextStyle(x => x.FontSize(7.5f));
    private static string Money(decimal? v) => v.HasValue ? $"INR {v.Value:N2}" : "not available";
}
