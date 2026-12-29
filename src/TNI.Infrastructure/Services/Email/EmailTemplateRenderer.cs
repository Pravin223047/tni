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
            <h2 style="margin:0 0 16px;color:#174f83 !important;font-size:24px;line-height:1.3;overflow-wrap:anywhere">{WebUtility.HtmlEncode(heading)}</h2>
            <p style="margin:0 0 20px">{WebUtility.HtmlEncode(intro)}</p>
            <p style="margin:0 0 20px"><a href="{url}" style="display:inline-block;background-color:#2563eb !important;color:#ffffff !important;text-decoration:none;font-weight:700;padding:13px 22px;border-radius:12px;box-shadow:0 10px 24px rgba(37,99,235,.28)">{WebUtility.HtmlEncode(buttonText)}</a></p>
            <p style="margin:0 0 12px">{WebUtility.HtmlEncode(expiryNote)}</p>
            <p style="margin:0;font-size:12px;color:#68788a;overflow-wrap:anywhere;word-break:break-word">If the button does not work, copy this link into your browser:<br/><a href="{url}" style="color:#1765a8;overflow-wrap:anywhere;word-break:break-all">{url}</a></p>
            """;
        var plain = $"TNI Intelligence\n\n{heading}\n\n{intro}\n\n{buttonText}: {actionUrl}\n\n{expiryNote}\n\nLearning & Development Team\nYASH Technologies";
        return (Wrap(heading, body), plain);
    }

    public string Wrap(string title, string bodyHtml, string? confidentialLabel = null)
    {
        var confidential = string.IsNullOrWhiteSpace(confidentialLabel)
            ? string.Empty
            : "<div style='display:inline-block;margin-top:8px;padding:4px 10px;border:1px solid rgba(255,255,255,.35);border-radius:999px;background:rgba(255,255,255,.12);color:#fecdd3 !important;background-color:#312e81 !important;font-size:11px;font-weight:700;letter-spacing:.08em;text-transform:uppercase'>" + WebUtility.HtmlEncode(confidentialLabel) + "</div>";
        var darkModeCss = """:root{color-scheme:light dark}body{margin:0!important;padding:24px 12px!important;width:100%!important;box-sizing:border-box!important;background-color:#eef4ff!important}.tni-shell{width:100%!important;max-width:680px!important;margin:0 auto!important;border-radius:24px!important;background-color:#ffffff!important;box-shadow:0 18px 45px rgba(7,27,69,.18)!important;border:1px solid #dbeafe!important}@media (max-width:640px){body{padding:12px 8px!important}.tni-shell{border-radius:18px!important}}@media (prefers-color-scheme:dark){body{background-color:#020617!important}.tni-shell{border-color:#334155!important;box-shadow:0 18px 45px rgba(0,0,0,.45)!important}}.tni-header{background-color:#071b45!important;color:#ffffff!important}.tni-header *{color:#ffffff!important;-webkit-text-fill-color:#ffffff!important}.tni-header .tni-subtitle{color:#bfdbfe!important;-webkit-text-fill-color:#bfdbfe!important}.tni-content{background-color:#ffffff!important;color:#1e293b!important}.tni-content *{color:#1e293b!important}.tni-content a{color:#1d4ed8!important}.tni-status-card{background-color:#172554!important;color:#ffffff!important}.tni-status-card *{color:#ffffff!important;-webkit-text-fill-color:#ffffff!important}.tni-footer{background-color:#071b45!important;color:#e2e8f0!important}.tni-footer *{color:#e2e8f0!important;-webkit-text-fill-color:#e2e8f0!important;border-color:#334155!important}.tni-logo{background-color:#ffffff!important}[data-ogsc] .tni-header *,[data-ogsb] .tni-header *{color:#ffffff!important}[data-ogsc] .tni-footer *,[data-ogsb] .tni-footer *{color:#e2e8f0!important}[data-ogsc] .tni-content *,[data-ogsb] .tni-content *{color:#1e293b!important}""";
        return $"""
        <!doctype html><html><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><meta name="color-scheme" content="light dark"><meta name="supported-color-schemes" content="light dark"><style>{darkModeCss}</style><title>{WebUtility.HtmlEncode(title)}</title></head>
        <body class="tni-body" bgcolor="#eef4ff" style="margin:0;padding:24px 12px;width:100%;box-sizing:border-box;background-color:#eef4ff !important;font-family:Arial,Helvetica,sans-serif;color:#1e293b !important">
        <div class="tni-shell" bgcolor="#ffffff" style="box-sizing:border-box;width:100%;max-width:680px;margin:0 auto;background-color:#ffffff !important;color:#1e293b !important;border:1px solid #dbeafe;border-radius:24px;overflow:hidden;box-shadow:0 18px 45px rgba(7,27,69,.18)">
          <div bgcolor="#2563eb" style="height:5px;background-color:#2563eb !important"></div>
          <div class="tni-header" bgcolor="#071b45" style="padding:20px 22px;background-color:#071b45 !important;color:#ffffff !important">
            <table role="presentation" cellpadding="0" cellspacing="0" border="0" width="100%" style="width:100%;border-collapse:collapse;table-layout:fixed"><tr>
              <td style="width:64%;vertical-align:middle;overflow-wrap:anywhere">
                <table role="presentation" cellpadding="0" cellspacing="0" border="0" style="border-collapse:collapse"><tr>
                  <td style="vertical-align:middle;padding-right:12px"><img class="tni-logo" src="cid:tni-logo" alt="TNI Intelligence logo" width="48" height="48" style="display:block;width:48px;height:48px;object-fit:contain;background-color:#ffffff !important;border-radius:14px;padding:4px;box-sizing:border-box" /></td>
                  <td style="vertical-align:middle"><div style="font-size:22px;font-weight:800;color:#ffffff !important;-webkit-text-fill-color:#ffffff;line-height:1.2;letter-spacing:-.02em">TNI Intelligence</div><div class="tni-subtitle" style="font-size:13px;color:#bfdbfe !important;-webkit-text-fill-color:#bfdbfe;margin-top:2px">Employee Portal · Learning &amp; Development</div>{confidential}</td>
                </tr></table>
              </td>
              <td align="right" style="width:36%;text-align:right;vertical-align:middle"><span class="tni-logo" bgcolor="#ffffff" style="display:inline-block;background-color:#ffffff !important;border-radius:14px;padding:8px 10px;box-shadow:0 12px 28px rgba(3,7,18,.28)"><img src="cid:yash-logo" alt="YASH Technologies logo" width="104" style="display:block;width:104px;max-width:100%;height:auto" /></span></td>
            </tr></table>
          </div>
          <div class="tni-content" bgcolor="#ffffff" style="background-color:#ffffff !important;color:#1e293b !important;padding:26px 22px;line-height:1.65;font-size:14px;overflow-wrap:anywhere;word-break:break-word">{bodyHtml}</div>
          <div class="tni-footer" bgcolor="#071b45" style="padding:20px 22px;background-color:#071b45 !important;color:#e2e8f0 !important;border-top:1px solid #334155">
            <div bgcolor="#22d3ee" style="height:4px;width:64px;border-radius:999px;background-color:#22d3ee !important;margin-bottom:12px"></div>
            <div style="font-size:15px;font-weight:800;color:#ffffff !important;-webkit-text-fill-color:#ffffff">TNI Intelligence</div>
            <div style="font-size:12px;color:#cbd5e1 !important;-webkit-text-fill-color:#cbd5e1;margin-top:4px">Enterprise intelligence for certification, documents and HR workflows.</div>
            <div style="font-size:11px;color:#cbd5e1 !important;-webkit-text-fill-color:#cbd5e1;border-top:1px solid #334155;padding-top:12px;margin-top:14px">Certification · Documents · HR Workflows<br/>Automated message from TNI Intelligence · YASH Technologies. Please do not share confidential claim information.</div>
          </div>
        </div></body></html>
        """;
    }

    public string? PublicUrl(string path)
    {
        var configured = configuration["App:PublicBaseUrl"] ?? configuration["Verification:BaseUrl"];
        if (!Uri.TryCreate(configured, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            string.IsNullOrWhiteSpace(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo))
            return null;
        return new Uri(uri.ToString().TrimEnd('/') + "/" + path.TrimStart('/')).ToString();
    }

    public string Money(decimal? value) => value.HasValue
        ? $"₹{value.Value.ToString("N2", CultureInfo.GetCultureInfo("en-IN"))} (INR)"
        : "Not applicable";
}
