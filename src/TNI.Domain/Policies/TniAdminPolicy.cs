namespace TNI.Domain.Policies;

/// <summary>The single hardcoded, website-only TNI administrator identity. It has no
/// mailbox: first registration sets its own password and activates immediately, while
/// every other account uses normal company-email verification. No password is stored here.</summary>
public static class TniAdminPolicy
{
    public const string AdminEmail = "admin.tni@yash.com";
    public const string AdminRole = "TniAdmin";
    public const string AuthorizationPolicy = "TniAdminOnly";
    public static bool IsAdminEmail(string? email) =>
        string.Equals(email?.Trim(), AdminEmail, StringComparison.OrdinalIgnoreCase);
}
