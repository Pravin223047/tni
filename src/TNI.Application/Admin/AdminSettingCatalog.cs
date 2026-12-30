namespace TNI.Application.Admin;

/// <summary>Single source of truth for Admin-managed setting keys and the
/// application defaults shown when a value has not been saved yet. The API
/// returns these defaults instead of empty strings so Admin forms never
/// render blank (or a black colour picker) for unsaved settings.</summary>
public static class AdminSettingCatalog
{
    public static readonly string[] Keys = ["Branding.AppName","Branding.LogoUrl","Branding.PrimaryColor","Branding.SupportEmail","Policy.ReimbursementCapInr","Policy.SubmissionWindowDays","Policy.RetentionMonths","Notifications.HrEmail","Notifications.FinanceEmail","Notifications.Enabled","Saarthi.Enabled","Saarthi.WelcomeMessage","Support.HrEscalationEmail","Support.ResponseSlaDays"];
    public static readonly string[] PublicKeys = ["Branding.AppName","Branding.LogoUrl","Branding.PrimaryColor","Branding.SupportEmail","Policy.ReimbursementCapInr","Policy.SubmissionWindowDays","Policy.RetentionMonths","Saarthi.Enabled","Saarthi.WelcomeMessage","Support.HrEscalationEmail","Support.ResponseSlaDays"];

    private static readonly IReadOnlyDictionary<string, string> Defaults =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Branding.AppName"] = "TNI Intelligence",
            ["Branding.LogoUrl"] = "/tni-intelligence-logo.webp",
            ["Branding.PrimaryColor"] = "#2563eb",
            ["Branding.SupportEmail"] = "admin.tni@yash.com",
            ["Policy.ReimbursementCapInr"] = "300000",
            ["Policy.SubmissionWindowDays"] = "90",
            ["Policy.RetentionMonths"] = "6",
            ["Notifications.HrEmail"] = "admin.tni@yash.com",
            ["Notifications.FinanceEmail"] = "admin.tni@yash.com",
            ["Notifications.Enabled"] = "true",
            ["Saarthi.Enabled"] = "true",
            ["Saarthi.WelcomeMessage"] = "Hello, I am TNI Saarthi — your intelligent guide for TNI Intelligence. How can I help you today?",
            ["Support.HrEscalationEmail"] = "admin.tni@yash.com",
            ["Support.ResponseSlaDays"] = "1",
        };

    public static string DefaultValue(string key) =>
        Defaults.TryGetValue(key, out var value) ? value : "";

    /// <summary>Saved value wins; a missing or blank saved row falls back to
    /// the application default instead of blanking the form.</summary>
    public static string Resolve(string key, string? savedValue) =>
        string.IsNullOrWhiteSpace(savedValue) ? DefaultValue(key) : savedValue;
}
