using Microsoft.AspNetCore.Identity;

using TNI.Application.Abstractions.Authentication;

using TNI.Infrastructure.Identity;

namespace TNI.Infrastructure.Services.Authentication;

public sealed class EmployeeLoginService : IEmployeeLoginService

{

    private readonly UserManager<ApplicationUser> _userManager;

    private readonly SignInManager<ApplicationUser> _signInManager;

    public EmployeeLoginService(

        UserManager<ApplicationUser> userManager,

        SignInManager<ApplicationUser> signInManager)

    {

        _userManager = userManager;

        _signInManager = signInManager;

    }

    public async Task<AuthenticatedEmployee?> AuthenticateAsync(

        string email,

        string password,

        CancellationToken cancellationToken)

    {

        cancellationToken.ThrowIfCancellationRequested();

        var user = await _userManager.FindByEmailAsync(email);

        // Use the same response for unknown, unverified and invalid accounts.

        if (user is null)

            return null;

        // Both verification flags must be true.

        if (!user.EmailConfirmed || !user.IsCompanyEmailVerified)

            return null;

        var signInResult = await _signInManager.CheckPasswordSignInAsync(

            user,

            password,

            lockoutOnFailure: true);

        if (!signInResult.Succeeded)

            return null;

        var roles = await _userManager.GetRolesAsync(user);

        return new AuthenticatedEmployee(

            user.Id,

            user.EmployeeId,

            user.FullName,

            user.Email ?? string.Empty,

            roles.ToArray());

    }

}
 