using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TNI.Infrastructure.Identity;
using TNI.Domain.Policies;

namespace TNI.Infrastructure.Identity;

/// <summary>Creates application roles and optionally grants the configured existing account initial administrator access.</summary>
public sealed class IdentityRoleProvisioningService : IHostedService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<IdentityRoleProvisioningService> _logger;

    public IdentityRoleProvisioningService(IServiceScopeFactory scopeFactory, IConfiguration configuration,
        ILogger<IdentityRoleProvisioningService> logger)
    { _scopeFactory = scopeFactory; _configuration = configuration; _logger = logger; }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        foreach (var roleName in new[] { "Employee", "HRReviewer", "TniAdmin" })
        {
            if (await roles.RoleExistsAsync(roleName)) continue;
            var result = await roles.CreateAsync(new IdentityRole<Guid>(roleName));
            if (!result.Succeeded)
                throw new InvalidOperationException($"Could not provision identity role '{roleName}': {string.Join("; ", result.Errors.Select(x => x.Code))}");
        }

        // Backfill the Employee role for existing accounts without changing their credentials.
        foreach (var employee in users.Users.ToList())
        {
            if (!await users.IsInRoleAsync(employee, "Employee"))
            {
                var employeeRoleResult = await users.AddToRoleAsync(employee, "Employee");
                if (!employeeRoleResult.Succeeded)
                    throw new InvalidOperationException("Could not provision the Employee role for an existing account.");
            }
        }

        // Only the single hardcoded administrator may hold TniAdmin. Any other
        // account (including a previously configured initial admin) is demoted.
        foreach (var holder in await users.GetUsersInRoleAsync(TniAdminPolicy.AdminRole))
        {
            if (TniAdminPolicy.IsAdminEmail(holder.Email)) continue;
            var remove = await users.RemoveFromRoleAsync(holder, TniAdminPolicy.AdminRole);
            if (!remove.Succeeded) throw new InvalidOperationException("Could not remove administrator role from a non-admin account.");
            _logger.LogWarning("Administrator role removed from a non-admin account.");
        }
        var admin = await users.FindByEmailAsync(TniAdminPolicy.AdminEmail);
        if (admin is null)
        {
            _logger.LogInformation("Administrator account not registered yet; register it once on the normal sign-up page to activate it without email verification.");
            return;
        }
        if (!admin.EmailConfirmed || !admin.IsCompanyEmailVerified)
        {
            _logger.LogWarning("Administrator account exists but is not activated yet; it will activate on first sign-in with its registered password.");
            return;
        }
        if (!await users.IsInRoleAsync(admin, TniAdminPolicy.AdminRole))
        {
            var result = await users.AddToRoleAsync(admin, TniAdminPolicy.AdminRole);
            if (!result.Succeeded) throw new InvalidOperationException("Could not assign the administrator role.");
            _logger.LogWarning("Administrator role assigned to the hardcoded administrator account.");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
