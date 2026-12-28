using System.Globalization;
using System.Net;
using Microsoft.Extensions.Configuration;
using TNI.Application.Abstractions.Email;

namespace TNI.Infrastructure.Services.Email;

public sealed class EmailTemplateRenderer(IConfiguration configuration) : IEmailTemplateRenderer
{
    public (string Html, string Plain) RenderAction(
        string heading, string intro, string buttonText, string actionUrl, string expiryNote)
    {
        var url = WebUtility.HtmlEncode(actionUrl);
        var body = $"""
            <h2 style="margin:0 0 16px;color:#174f83;font-size:24px;line-height:1.3;overflow-wrap:anywhere">{WebUtility.HtmlEncode(heading)}</h2>
            <p style="margin:0 0 20px">{WebUtility.HtmlEncode(intro)}</p>
            <p style="margin:0 0 20px"><a href="{url}" style="display:inline-block;background:#1765a8;color:#fff;text-decoration:none;font-weight:700;padding:13px 22px;border-radius:8px">{WebUtility.HtmlEncode(buttonText)}</a></p>
            <p style="margin:0 0 12px">{WebUtility.HtmlEncode(expiryNote)}</p>
            <p style="margin:0;font-size:12px;color:#68788a;overflow-wrap:anywhere;word-break:break-word">If the button does not work, copy this link into your browser:<br/><a href="{url}" style="color:#1765a8;overflow-wrap:anywhere;word-break:break-all">{url}</a></p>
            """;
        var plain = $"TNI Intelligence\n\n{heading}\n\n{intro}\n\n{buttonText}: {actionUrl}\n\n{expiryNote}\n\nLearning & Development Team\nYASH Technologies";
        return (Wrap(heading, body), plain);
    }

    public string Wrap(string title, string bodyHtml, string? confidentialLabel = null) => $"""
        <!doctype html><html><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>{WebUtility.HtmlEncode(title)}</title></head>
        <body style="margin:0;padding:16px;background:#f3f6fa;font-family:Arial,Helvetica,sans-serif;color:#263445">
        <div style="box-sizing:border-box;width:100%;max-width:680px;margin:0 auto;background:#fff;border:1px solid #dce4ee;border-radius:12px;overflow:hidden">
          <div style="padding:18px 20px;border-bottom:4px solid #1765a8">
            <table role="presentation" cellpadding="0" cellspacing="0" border="0" width="100%" style="width:100%;border-collapse:collapse;table-layout:fixed"><tr>
              <td style="width:68%;vertical-align:middle;overflow-wrap:anywhere"><div style="font-size:22px;font-weight:700;color:#174f83;line-height:1.25">TNI Intelligence</div><div style="font-size:13px;color:#68788a">Learning &amp; Development</div>{(string.IsNullOrWhiteSpace(confidentialLabel) ? "" : $"<div style="font-size:11px;color:#8a3440;font-weight:700;margin-top:4px">{WebUtility.HtmlEncode(confidentialLabel)}</div>")}</td>
              <td style="width:32%;text-align:right;vertical-align:middle"><img src="cid:yash-logo" alt="YASH Technologies" width="96" style="display:block;width:96px;max-width:100%;height:auto;margin-left:auto" /></td>
            </tr></table>
          </div>
          <div style="padding:24px 20px;line-height:1.65;font-size:14px;overflow-wrap:anywhere;word-break:break-word">{bodyHtml}
            <p style="font-size:11px;color:#718096;border-top:1px solid #e5eaf0;padding-top:12px;margin:24px 0 0">TNI Intelligence · YASH Technologies. This is an automated message; please do not share confidential claim information.</p>
          </div>
        </div></body></html>
        """;

    public string? PublicUrl(string path)
    {
        var configured = configuration["App:PublicBaseUrl"] ?? configuration["Verification:BaseUrl"];
        if (!Uri.TryCreate(configured, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            string.IsNullOrWhiteSpace(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo))
            return null;
        return new Uri(uri, path.TrimStart('/')).ToString();
    }

    public string Money(decimal? value) => value.HasValue
        ? $"₹{value.Value.ToString("N2", CultureInfo.GetCultureInfo("en-IN"))} (INR)"
        : "Not applicable";
}
