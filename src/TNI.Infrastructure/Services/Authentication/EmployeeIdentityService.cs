using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TNI.Application.Abstractions.Authentication;
using TNI.Application.Features.Authentication.Commands.RegisterEmployee;
using TNI.Domain.Entities;
using TNI.Domain.Policies;
using TNI.Infrastructure.Persistence.Context;
using TNI.Infrastructure.Identity;
namespace TNI.Infrastructure.Services.Authentication;
public class EmployeeIdentityService : IEmployeeIdentityService
{
   private readonly UserManager<ApplicationUser> _userManager;
   private readonly TNIIntelligenceDbContext _db;
   public EmployeeIdentityService(
       UserManager<ApplicationUser> userManager,
       TNIIntelligenceDbContext db)
   {
       _userManager = userManager;
       _db = db;
   }
    public async Task<Guid> RegisterEmployeeAsync(
        string employeeId,
        string fullName,
        string email,
        string password,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var isWebsiteAdmin = TniAdminPolicy.IsAdminEmail(email);
        var accountEmail = isWebsiteAdmin ? TniAdminPolicy.AdminEmail : email.Trim();
        var normalizedEmail = accountEmail.ToUpperInvariant();
        // One account per employee ID and per email/username. In particular, once
        // the website-only administrator exists, registration can never replace it
        // or reset its password (the unique NormalizedUserName index is the race guard).
        var existingEmployee = await _userManager.Users
            .AnyAsync(
                u => u.EmployeeId == employeeId
                    || u.NormalizedEmail == normalizedEmail
                    || u.NormalizedUserName == normalizedEmail,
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
            Email = accountEmail,
            UserName = accountEmail,
            // The exact administrator is a website-only identity with no mailbox,
            // so first registration is its activation. All other users start unverified.
            EmailConfirmed = isWebsiteAdmin,
            IsCompanyEmailVerified = isWebsiteAdmin,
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

        var roles = isWebsiteAdmin
            ? new[] { "Employee", TniAdminPolicy.AdminRole }
            : new[] { "Employee" };
        foreach (var role in roles)
        {
            var roleResult = await _userManager.AddToRoleAsync(user, role);
            if (!roleResult.Succeeded)
            {
                await _userManager.DeleteAsync(user);
                var errors = string.Join("; ", roleResult.Errors.Select(e => e.Description));
                throw new InvalidOperationException($"{role} role assignment failed: {errors}");
            }
        }

        if (isWebsiteAdmin)
        {
            _db.TniAdminAuditLogs.Add(TniAdminAuditLog.Create(
                "AdministratorBootstrap",
                "Website-only administrator registered once and activated without mailbox verification.",
                TniAdminPolicy.AdminEmail));
            try { await _db.SaveChangesAsync(cancellationToken); }
            catch { await _userManager.DeleteAsync(user); throw; }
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
        if (user is null || TniAdminPolicy.IsAdminEmail(user.Email) || !user.EmailConfirmed || !user.IsCompanyEmailVerified)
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
        if (user is null || TniAdminPolicy.IsAdminEmail(user.Email) || !user.EmailConfirmed || !user.IsCompanyEmailVerified)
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
        if (user is null || TniAdminPolicy.IsAdminEmail(user.Email) || user.EmailConfirmed || user.IsCompanyEmailVerified)
        {
            return null;
        }

        var token = await _userManager.GenerateEmailConfirmationTokenAsync(user);
        return (user.Id, user.Email!, token);
    }


}