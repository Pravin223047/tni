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

        const string resourceName = "TNI.Infrastructure.Assets.pdf-background.webp";
        using var stream = typeof(FinalDecisionPdfGenerator).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Required PDF background resource '{resourceName}' was not found.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        var pdf = new FinalDecisionPdfDocument(data, branding.Value, memory.ToArray()).GeneratePdf();
        return Task.FromResult(pdf);
    }
}
