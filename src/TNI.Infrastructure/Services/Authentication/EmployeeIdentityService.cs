using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TNI.Application.Abstractions.Authentication;
using TNI.Application.Features.Authentication.Commands.RegisterEmployee;
using TNI.Infrastructure.Identity;
namespace TNI.Infrastructure.Services.Authentication;
public class EmployeeIdentityService : IEmployeeIdentityService
{
   private readonly UserManager<ApplicationUser> _userManager;
   public EmployeeIdentityService(
       UserManager<ApplicationUser> userManager)
   {
       _userManager = userManager;
   }
    public async Task<Guid> RegisterEmployeeAsync(
        string employeeId,
        string fullName,
        string email,
        string password,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var existingEmployee = await _userManager.Users
            .AnyAsync(
                u => u.EmployeeId == employeeId,
                cancellationToken);
        if (existingEmployee)
        {
            throw new EmployeeAlreadyExistsException();
        }
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            EmployeeId = employeeId,
            FullName = fullName,
            Email = email,
            UserName = email,
            IsCompanyEmailVerified = false,
            CreatedAt = DateTime.UtcNow
        };
        var result = await _userManager.CreateAsync(
            user,
            password);
        if (!result.Succeeded)
        {
            var errors = string.Join(
                "; ",
                result.Errors.Select(e => e.Description));
            throw new InvalidOperationException(errors);
        }

        // Every public registration creates an employee account only.
        var employeeRole = await _userManager.AddToRoleAsync(user, "Employee");
        if (!employeeRole.Succeeded)
        {
            await _userManager.DeleteAsync(user);
            var errors = string.Join("; ", employeeRole.Errors.Select(e => e.Description));
            throw new InvalidOperationException($"Employee role assignment failed: {errors}");
        }

        return user.Id;
    }

    public async Task<string> GenerateEmailConfirmationTokenAsync(
         Guid userId,
         CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            throw new InvalidOperationException(
                "Employee account not found.");
        }
        if (user.IsCompanyEmailVerified)
        {
            throw new InvalidOperationException(
                "Employee email is already verified.");
        }

        var token = await _userManager.GenerateEmailConfirmationTokenAsync(user);
        return token;
    }
    
    public async Task<EmailConfirmationStatus> ConfirmEmailAsync(
        Guid userId,
        string token,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            throw new InvalidOperationException(
                "Employee account not found.");
        }

        var wasAlreadyVerified = user.IsCompanyEmailVerified;
        var result = await _userManager.ConfirmEmailAsync(user, token);
        if (!result.Succeeded)
        {
            var errors = string.Join(
                "; ",
                result.Errors.Select(e => e.Description));
            throw new InvalidOperationException(errors);
        }

        if (wasAlreadyVerified)
        {
            return EmailConfirmationStatus.AlreadyVerified;
        }

        user.IsCompanyEmailVerified = true;
        var updatedResult = await _userManager.UpdateAsync(user);
        return updatedResult.Succeeded
            ? EmailConfirmationStatus.Confirmed
            : EmailConfirmationStatus.Failed;
    }
    

    public async Task<(Guid UserId, string Email, string Token)?> GeneratePasswordResetTokenAsync(
        string email,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await _userManager.FindByEmailAsync(email.Trim());
        if (user is null || !user.EmailConfirmed || !user.IsCompanyEmailVerified)
        {
            return null;
        }

        var token = await _userManager.GeneratePasswordResetTokenAsync(user);
        return (user.Id, user.Email!, token);
    }

    public async Task<bool> ResetPasswordAsync(
        Guid userId,
        string token,
        string newPassword,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null || !user.EmailConfirmed || !user.IsCompanyEmailVerified)
        {
            return false;
        }

        var result = await _userManager.ResetPasswordAsync(user, token, newPassword);
        return result.Succeeded;
    }

    public async Task<(Guid UserId, string Email, string Token)?> GenerateEmailVerificationResendTokenAsync(
        string email,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await _userManager.FindByEmailAsync(email.Trim());
        if (user is null || user.EmailConfirmed || user.IsCompanyEmailVerified)
        {
            return null;
        }

        var token = await _userManager.GenerateEmailConfirmationTokenAsync(user);
        return (user.Id, user.Email!, token);
    }


}