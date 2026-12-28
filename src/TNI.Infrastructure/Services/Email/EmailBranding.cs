using MimeKit;

namespace TNI.Infrastructure.Services.Email;

internal static class EmailBranding
{
    public static void AddLinkedLogos(BodyBuilder builder)
    {
        Add(builder, "tni-logo.png", "TNI.Infrastructure.Assets.tni-logo.png", "tni-logo");
        Add(builder, "yash-logo.jpg", "TNI.Infrastructure.Assets.yash-logo.jpg", "yash-logo");
    }

    private static void Add(BodyBuilder builder, string fileName, string resourceName, string contentId)
    {
        using var stream = typeof(EmailBranding).Assembly.GetManifestResourceStream(resourceName);
        if (stream is not null)
            builder.LinkedResources.Add(fileName, stream).ContentId = contentId;
    }
}
