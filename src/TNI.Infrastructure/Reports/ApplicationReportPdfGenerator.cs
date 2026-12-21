using Microsoft.Extensions.Options;
using QuestPDF.Fluent;
using TNI.Application.Abstractions.Reports;
using TNI.Infrastructure.Configuration;
using TNI.Infrastructure.Reports.Documents;

namespace TNI.Infrastructure.Reports;

/// <summary>
/// Generates separate employee and HR PDFs from audience-specific data
/// supplied by IApplicationReportDataProvider.
/// </summary>
public sealed class ApplicationReportPdfGenerator : IApplicationReportGenerator
{
    private readonly IApplicationReportDataProvider _dataProvider;
    private readonly TniReportBrandingOptions _branding;

    public ApplicationReportPdfGenerator(
        IApplicationReportDataProvider dataProvider,
        IOptions<TniReportBrandingOptions> branding)
    {
        _dataProvider = dataProvider
            ?? throw new ArgumentNullException(nameof(dataProvider));
        _branding = branding?.Value
            ?? throw new ArgumentNullException(nameof(branding));
    }

    public async Task<byte[]> GenerateEmployeeReportAsync(
        Guid assessmentId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var data = await _dataProvider.GetEmployeeReportDataAsync(
            assessmentId,
            cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();

        var document = new CorporateReportDocument(data, _branding);
        var pdf = document.GeneratePdf();

        cancellationToken.ThrowIfCancellationRequested();
        return pdf;
    }

    public async Task<byte[]> GenerateHrReportAsync(
        Guid assessmentId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var data = await _dataProvider.GetHrReportDataAsync(
            assessmentId,
            cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();

        var document = new CorporateReportDocument(data, _branding);
        var pdf = document.GeneratePdf();

        cancellationToken.ThrowIfCancellationRequested();
        return pdf;
    }
}
