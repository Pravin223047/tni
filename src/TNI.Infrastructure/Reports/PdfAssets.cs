namespace TNI.Infrastructure.Reports;

/// <summary>
/// Shared embedded PDF assets. Every generated PDF (application
/// reports, final-decision/claim-approval letters and the training
/// sponsorship letter) uses the same provided PDF background image,
/// and the YASH logo stands in as the approval signature until the
/// Admin uploads a real signature image.
/// </summary>
internal static class PdfAssets
{
    public static byte[] Background() => Load("TNI.Infrastructure.Assets.pdf-background.webp");

    public static byte[] YashLogo() => Load("TNI.Infrastructure.Assets.yash-logo.webp");

    private static byte[] Load(string resourceName)
    {
        using var stream = typeof(PdfAssets).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Required PDF asset '{resourceName}' was not found.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}
