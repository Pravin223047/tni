namespace TNI.Application.Abstractions.Email;

public interface IEmailTemplateRenderer
{
    (string Html, string Plain) RenderAction(
        string heading, string intro, string buttonText, string actionUrl, string expiryNote);
    string Wrap(string title, string bodyHtml, string? confidentialLabel = null);
    string? PublicUrl(string path);
    string Money(decimal? value);
}
