using Microsoft.Extensions.Options;
using QuestPDF.Fluent;
using TNI.Application.Abstractions.Reports;
using TNI.Application.Features.FinalDecisions.Models;
using TNI.Infrastructure.Configuration;
using TNI.Infrastructure.Reports.Documents;

namespace TNI.Infrastructure.Reports;

public sealed class FinalDecisionPdfGenerator(IOptions<TniReportBrandingOptions> branding) : IFinalDecisionPdfGenerator
{
    public Task<byte[]> GenerateAsync(FinalDecisionPdfData data, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(data);
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(data.ApplicationNumber) || string.IsNullOrWhiteSpace(data.DecisionType))
            throw new ArgumentException("Final decision PDF data requires an application number and decision type.", nameof(data));

        // Until the Admin uploads a real approval signature, the
        // YASH logo is used as the signature image on claim approval.
        if (data.DecisionType == "Approve" && data.SignatureBytes is not { Length: > 0 })
            data.SignatureBytes = PdfAssets.YashLogo();
        var pdf = new FinalDecisionPdfDocument(data, branding.Value, PdfAssets.Background()).GeneratePdf();
        return Task.FromResult(pdf);
    }
}
