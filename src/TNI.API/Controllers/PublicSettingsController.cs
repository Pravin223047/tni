using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TNI.Infrastructure.Persistence.Context;

namespace TNI.API.Controllers;

/// <summary>Safe, non-secret settings consumed by employee-facing pages.
/// Notification recipients and other Admin-only values are never exposed here.</summary>
[ApiController]
[Route("api/settings/public")]
[AllowAnonymous]
public sealed class PublicSettingsController(TNIIntelligenceDbContext db) : ControllerBase
{
    private static readonly string[] PublicKeys =
    [
        "Branding.AppName", "Branding.LogoUrl", "Branding.PrimaryColor", "Branding.SupportEmail",
        "Policy.ReimbursementCapInr", "Policy.SubmissionWindowDays", "Policy.RetentionMonths",
        "Saarthi.Enabled", "Saarthi.WelcomeMessage",
        "Support.HrEscalationEmail", "Support.ResponseSlaDays"
    ];

    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var saved = await db.TniAdminSettings.AsNoTracking()
            .Where(x => PublicKeys.Contains(x.Key))
            .ToDictionaryAsync(x => x.Key, x => x.Value, ct);
        return Ok(PublicKeys.Select(key => new { key, value = saved.GetValueOrDefault(key, "") }));
    }
}
