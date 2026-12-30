using Microsoft.AspNetCore.Identity;
using TNI.Application.Abstractions.Authentication;
using TNI.Infrastructure.Identity;
using TNI.Domain.Policies;

namespace TNI.Infrastructure.Services.Authentication;

public sealed class EmployeeLoginService : IEmployeeLoginService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;

    public EmployeeLoginService(UserManager<ApplicationUser> userManager, SignInManager<ApplicationUser> signInManager)
    {
        _userManager = userManager;
        _signInManager = signInManager;
    }

    public async Task<EmployeeLoginResult> AuthenticateAsync(string email, string password, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await _userManager.FindByEmailAsync(email);
        if (user is null)
            return new EmployeeLoginResult(EmployeeLoginStatus.InvalidCredentials);

        // Verify the password before revealing the unconfirmed-email state.
        // CheckPasswordAsync is intentional here: SignInManager's pre-check can
        // reject unconfirmed users before checking their password.
        if (!user.EmailConfirmed || !user.IsCompanyEmailVerified)
        {
            if (await _userManager.IsLockedOutAsync(user))
                return new EmployeeLoginResult(EmployeeLoginStatus.InvalidCredentials);

            var passwordMatches = await _userManager.CheckPasswordAsync(user, password);
            if (!passwordMatches)
            {
                if (_userManager.SupportsUserLockout && user.LockoutEnabled)
                    await _userManager.AccessFailedAsync(user);

                return new EmployeeLoginResult(EmployeeLoginStatus.InvalidCredentials);
            }

            if (_userManager.SupportsUserLockout && user.LockoutEnabled)
                await _userManager.ResetAccessFailedCountAsync(user);

            return new EmployeeLoginResult(EmployeeLoginStatus.EmailUnconfirmed);
        }

        var signInResult = await _signInManager.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);
        if (!signInResult.Succeeded)
            return new EmployeeLoginResult(EmployeeLoginStatus.InvalidCredentials);

        // Bootstrap/refresh the single hardcoded administrator on verified login;
        // no hardcoded password exists anywhere.
        var isAdmin = TniAdminPolicy.IsAdminEmail(user.Email);
        var hasAdminRole = await _userManager.IsInRoleAsync(user, TniAdminPolicy.AdminRole);
        if (isAdmin && !hasAdminRole) await _userManager.AddToRoleAsync(user, TniAdminPolicy.AdminRole);
        if (!isAdmin && hasAdminRole) await _userManager.RemoveFromRoleAsync(user, TniAdminPolicy.AdminRole);
        var roles = await _userManager.GetRolesAsync(user);
        var employee = new AuthenticatedEmployee(user.Id, user.EmployeeId, user.FullName, user.Email ?? string.Empty, roles.ToArray());
        return new EmployeeLoginResult(EmployeeLoginStatus.Succeeded, employee);
    }
}
