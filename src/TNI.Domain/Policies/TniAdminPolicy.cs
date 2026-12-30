namespace TNI.Domain.Policies;

/// <summary>The single hardcoded TNI administrator identity. No password is stored here;
/// the account registers and signs in through the normal verified company-email flow.</summary>
public static class TniAdminPolicy
{
    public const string AdminEmail = "admin.tni@yash.com";
    public const string AdminRole = "TniAdmin";
    public const string AuthorizationPolicy = "TniAdminOnly";
    public static bool IsAdminEmail(string? email) =>
        string.Equals(email?.Trim(), AdminEmail, StringComparison.OrdinalIgnoreCase);
}
