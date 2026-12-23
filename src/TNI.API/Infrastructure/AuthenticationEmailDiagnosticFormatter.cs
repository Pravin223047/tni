using System.Text.RegularExpressions;

namespace TNI.API.Infrastructure;

internal static partial class AuthenticationEmailDiagnosticFormatter
{
    public static string Format(Exception exception, params string?[] sensitiveValues)
    {
        var details = exception.ToString();
        foreach (var value in sensitiveValues.Where(value => !string.IsNullOrWhiteSpace(value)))
            details = details.Replace(value!, "[REDACTED]", StringComparison.OrdinalIgnoreCase);
        details = EmailAddressRegex().Replace(details, "[EMAIL-REDACTED]");
        details = UrlRegex().Replace(details, "[URL-REDACTED]");
        return details;
    }

    [GeneratedRegex("[A-Z0-9._%+-]+@[A-Z0-9.-]+\\.[A-Z]{2,}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EmailAddressRegex();

    [GeneratedRegex(@"https?://[^\s""'<>]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UrlRegex();
}
