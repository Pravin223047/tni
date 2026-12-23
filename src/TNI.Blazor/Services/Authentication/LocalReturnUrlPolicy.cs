namespace TNI.Blazor.Services.Authentication;

/// <summary>Single redirect policy for browser-originated authentication flows.</summary>
public static class LocalReturnUrlPolicy
{
    public static string Validate(string? value, string fallback = "/dashboard")
    {
        if (string.IsNullOrWhiteSpace(value) ||
            !value.StartsWith('/', StringComparison.Ordinal) ||
            value.StartsWith("//", StringComparison.Ordinal) ||
            value.StartsWith("/\\", StringComparison.Ordinal) ||
            value.Contains('\\') || value.Any(char.IsControl) ||
            !Uri.TryCreate(value, UriKind.Relative, out _))
            return fallback;

        return value;
    }

    public static string ReadQueryValue(IEnumerable<KeyValuePair<string, Microsoft.Extensions.Primitives.StringValues>> query, string name)
    {
        var pair = query.FirstOrDefault(x => x.Key.Equals(name, StringComparison.OrdinalIgnoreCase));
        return pair.Value.ToString();
    }
}
