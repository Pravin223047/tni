using MimeKit;

namespace TNI.Infrastructure.Services.Email;

internal static class EmailBranding
{
    public static void AddLinkedLogos(BodyBuilder builder)
    {
        Add(builder, "tni-logo.webp", "TNI.Infrastructure.Assets.tni-logo.webp", "tni-logo", "image/webp");
        Add(builder, "yash-logo.webp", "TNI.Infrastructure.Assets.yash-logo.webp", "yash-logo", "image/webp");
    }

    private static void Add(BodyBuilder builder, string fileName, string resourceName, string contentId, string contentType)
    {
        using var stream = typeof(EmailBranding).Assembly.GetManifestResourceStream(resourceName);
        if (stream is null) return;
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        var resource = builder.LinkedResources.Add(fileName, buffer.ToArray(), ContentType.Parse(contentType));
        resource.ContentId = contentId;
        resource.ContentDisposition = new ContentDisposition(ContentDisposition.Inline) { FileName = fileName };
    }
}
