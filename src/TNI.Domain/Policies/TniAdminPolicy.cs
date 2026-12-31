using System.Security.Claims;

namespace TNI.Domain.Policies;

/// <summary>The single hardcoded, website-only TNI administrator identity. It has no
/// mailbox: first registration sets its own password and activates immediately, while
/// every other account uses normal company-email verification. No password is stored here.</summary>
public static class TniAdminPolicy
{
    public const string AdminEmail = "admin.tni@yash.com";
    public const string AdminRole = "TniAdmin";
    public const string AuthorizationPolicy = "TniAdminOnly";
    /// <summary>HR area/API access: HRReviewer role, or the exact Admin
    /// (full-application access). A stray TniAdmin role on any other
    /// account never satisfies this policy.</summary>
    public const string HrAccessPolicy = "HrReviewerOrExactAdmin";
    public static bool IsAdminEmail(string? email) =>
        string.Equals(email?.Trim(), AdminEmail, StringComparison.OrdinalIgnoreCase);

    /// <summary>Exact Admin only: TniAdmin role AND the single hardcoded
    /// admin email claim. Used for full-application access (HR claims,
    /// employee pages/APIs) without granting the HRReviewer role.</summary>
    public static bool IsExactAdmin(ClaimsPrincipal? user) =>
        user is not null
        && user.IsInRole(AdminRole)
        && IsAdminEmail(user.FindFirst(ClaimTypes.Email)?.Value ?? user.FindFirst("email")?.Value);

    public static bool HasHrAccess(ClaimsPrincipal? user) =>
        user is not null && (user.IsInRole("HRReviewer") || IsExactAdmin(user));
}
