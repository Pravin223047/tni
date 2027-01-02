namespace TNI.Blazor.Components.Shared;

/// <summary>Page-shaped skeleton layouts. One reusable component renders
/// every variant so loading placeholders match each page's real content
/// instead of repeating one generic row skeleton everywhere.</summary>
public enum TniSkeletonVariant
{
    List,
    Table,
    Cards,
    Dashboard,
    Details,
    Form,
    Chart,
    Timeline,
    Settings
}

/// <summary>Maps a route to the skeleton shape of the page being opened,
/// used by the shell transition skeletons in both layouts.</summary>
public static class TniSkeletonVariantResolver
{
    public static (TniSkeletonVariant Variant, int Columns) ForRoute(string? route)
    {
        var path = (route ?? string.Empty).Split('?', '#')[0].Trim('/').ToLowerInvariant();
        return path switch
        {
            "dashboard" or "admin" or "admin/dashboard" => (TniSkeletonVariant.Dashboard, 4),
            "applications" => (TniSkeletonVariant.Table, 8),
            "hr/claims" => (TniSkeletonVariant.Table, 11),
            "hr/training-applications" or "training-applications" or "admin/training-applications"
                => (TniSkeletonVariant.Table, 8),
            "documents" or "admin/documents" => (TniSkeletonVariant.Cards, 3),
            "admin/claims" => (TniSkeletonVariant.Table, 8),
            "admin/users" or "admin/hr" or "admin/identity" or "admin/identity-access" or "admin/identity/users"
                => (TniSkeletonVariant.List, 1),
            "admin/audit" => (TniSkeletonVariant.Table, 4),
            "admin/reports" => (TniSkeletonVariant.Chart, 4),
            "admin/health" => (TniSkeletonVariant.Table, 7),
            "admin/notifications" => (TniSkeletonVariant.Table, 5),
            "admin/settings" or "admin/branding" or "admin/policy" => (TniSkeletonVariant.Settings, 2),
            "new-application" or "claim-reimbursement" or "training-applications/new"
                => (TniSkeletonVariant.Form, 3),
            _ when path.StartsWith("training-applications/", StringComparison.Ordinal)
                   && path.EndsWith("/edit", StringComparison.Ordinal)
                => (TniSkeletonVariant.Form, 3),
            _ when path.StartsWith("applications/", StringComparison.Ordinal)
                   || path.StartsWith("hr/claims/", StringComparison.Ordinal)
                   || path.StartsWith("training-applications/", StringComparison.Ordinal)
                => (TniSkeletonVariant.Details, 3),
            "support" or "resources" or "policy" => (TniSkeletonVariant.Cards, 3),
            _ => (TniSkeletonVariant.List, 1)
        };
    }
}
