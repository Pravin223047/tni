using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TNI.Infrastructure.Identity;

namespace TNI.Infrastructure.Identity;

/// <summary>Creates application roles and optionally grants the configured existing account bootstrap-admin access.</summary>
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

        var bootstrapEmail = _configuration["Identity:BootstrapAdminEmail"]?.Trim();
        if (string.IsNullOrWhiteSpace(bootstrapEmail))
        {
            _logger.LogInformation("Identity roles provisioned. No bootstrap administrator configured.");
            return;
        }

        var admin = await users.FindByEmailAsync(bootstrapEmail);
        if (admin is null)
        {
            _logger.LogWarning("Configured bootstrap administrator account was not found; no admin role was assigned.");
            return;
        }
        if (!admin.EmailConfirmed || !admin.IsCompanyEmailVerified)
            throw new InvalidOperationException("Bootstrap administrator must be an existing verified company account.");
        if (!await users.IsInRoleAsync(admin, "TniAdmin"))
        {
            var result = await users.AddToRoleAsync(admin, "TniAdmin");
            if (!result.Succeeded)
                throw new InvalidOperationException("Could not assign the bootstrap administrator role.");
            _logger.LogWarning("Bootstrap administrator role assigned to the configured existing account.");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
