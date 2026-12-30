using TNI.Application.Admin;

namespace TNI.Application.Tests;

/// <summary>Regression: unsaved Admin settings must render application
/// defaults, never blank values (blank colour picker showed #000000).</summary>
public sealed class AdminSettingCatalogTests
{
    [Theory]
    [InlineData("Branding.AppName", "TNI Intelligence")]
    [InlineData("Branding.LogoUrl", "/tni-intelligence-logo.webp")]
    [InlineData("Branding.PrimaryColor", "#2563eb")]
    [InlineData("Policy.SubmissionWindowDays", "90")]
    [InlineData("Policy.RetentionMonths", "6")]
    [InlineData("Notifications.Enabled", "true")]
    [InlineData("Saarthi.Enabled", "true")]
    [InlineData("Support.ResponseSlaDays", "1")]
    [InlineData("Branding.SupportEmail", "admin.tni@yash.com")]
    [InlineData("Policy.ReimbursementCapInr", "300000")]
    [InlineData("Notifications.HrEmail", "admin.tni@yash.com")]
    [InlineData("Notifications.FinanceEmail", "admin.tni@yash.com")]
    [InlineData("Saarthi.WelcomeMessage", "Hello, I am TNI Saarthi — your intelligent guide for TNI Intelligence. How can I help you today?")]
    [InlineData("Support.HrEscalationEmail", "admin.tni@yash.com")]
    public void Resolve_BlankSavedValue_ReturnsDefault(string key, string expected)
    {
        Assert.Equal(expected, AdminSettingCatalog.Resolve(key, ""));
        Assert.Equal(expected, AdminSettingCatalog.Resolve(key, null));
        Assert.Equal(expected, AdminSettingCatalog.Resolve(key, "   "));
    }

    [Fact]
    public void Resolve_SavedValue_WinsOverDefault()
    {
        Assert.Equal("#123456", AdminSettingCatalog.Resolve("Branding.PrimaryColor", "#123456"));
        Assert.Equal("false", AdminSettingCatalog.Resolve("Saarthi.Enabled", "false"));
    }

    [Fact]
    public void EveryKey_HasCatalogEntry_AndPublicKeysAreSubset()
    {
        Assert.All(AdminSettingCatalog.PublicKeys,
            key => Assert.Contains(key, AdminSettingCatalog.Keys));
        Assert.All(AdminSettingCatalog.Keys,
            key => Assert.False(string.IsNullOrWhiteSpace(AdminSettingCatalog.DefaultValue(key))));
    }
}
