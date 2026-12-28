
using Microsoft.Extensions.Options;
using QuestPDF.Fluent;
using TNI.Application.Abstractions.Reports;
using TNI.Infrastructure.Configuration;
using TNI.Infrastructure.Reports.Documents;

namespace TNI.Infrastructure.Reports;

public sealed class ApplicationReportPdfGenerator : IApplicationReportGenerator
{
    private readonly IApplicationReportDataProvider _provider;
    private readonly TniReportBrandingOptions _branding;

    public ApplicationReportPdfGenerator(
        IApplicationReportDataProvider provider,
        IOptions<TniReportBrandingOptions> branding)
    { _provider = provider; _branding = branding.Value; }

    public async Task<byte[]> GenerateEmployeeReportAsync(Guid assessmentId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var data = await _provider.GetEmployeeReportDataAsync(assessmentId, cancellationToken);
        return new CorporateReportDocument(data, _branding, LoadBackground()).GeneratePdf();
    }

    public async Task<byte[]> GenerateHrReportAsync(Guid assessmentId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var data = await _provider.GetHrReportDataAsync(assessmentId, cancellationToken);
        return new CorporateReportDocument(data, _branding, LoadBackground()).GeneratePdf();
    }

    private static byte[] LoadBackground()
    {
        const string resourceName = "TNI.Infrastructure.Assets.pdf-background.webp";
        var assembly = typeof(ApplicationReportPdfGenerator).Assembly;
        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Required PDF background resource '{resourceName}' was not found.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}
