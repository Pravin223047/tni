using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TNI.Infrastructure.Persistence.Context;
using TNI.Application.Admin;

namespace TNI.API.Controllers;

/// <summary>Safe, non-secret settings consumed by employee-facing pages.
/// Notification recipients and other Admin-only values are never exposed here.</summary>
[ApiController]
[Route("api/settings/public")]
[AllowAnonymous]
public sealed class PublicSettingsController(TNIIntelligenceDbContext db) : ControllerBase
{
    private static string[] PublicKeys => AdminSettingCatalog.PublicKeys;

    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var saved = await db.TniAdminSettings.AsNoTracking()
            .Where(x => PublicKeys.Contains(x.Key))
            .ToDictionaryAsync(x => x.Key, x => x.Value, ct);
        return Ok(PublicKeys.Select(key => new { key, value = AdminSettingCatalog.Resolve(key, saved.GetValueOrDefault(key)) }));
    }
}
