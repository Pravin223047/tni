using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using TNI.Application.Abstractions.Email;
using TNI.Infrastructure.Identity;
using TNI.Infrastructure.Persistence.Context;

namespace TNI.Infrastructure.Services.Email;

public sealed class ReportEmailRecipientProvider(
    TNIIntelligenceDbContext db,
    UserManager<ApplicationUser> userManager,
    IConfiguration configuration) : IReportEmailRecipientProvider
{
    public async Task<ReportEmailRecipient> GetEmployeeRecipientAsync(Guid applicationId, CancellationToken ct = default)
    {
        var application = await db.TniApplications.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == applicationId, ct)
            ?? throw new InvalidOperationException("ReportApplicationNotFound");

        var user = await userManager.FindByIdAsync(application.EmployeeUserId.ToString());
        if (user is null)
            return new ReportEmailRecipient(application.EmployeeUserId, null, false);

        var eligible = user.EmailConfirmed && user.IsCompanyEmailVerified &&
                       !string.IsNullOrWhiteSpace(user.Email);
        return new ReportEmailRecipient(user.Id, user.Email, eligible);
    }

    public async Task<IReadOnlyList<ReportEmailRecipient>> GetAuthorizedHrRecipientsAsync(CancellationToken ct = default)
    {
        var roleName = configuration["ReportEmail:HrRoleName"] ?? "HRReviewer";
        var users = await userManager.GetUsersInRoleAsync(roleName);
        return users
            .Select(user => new ReportEmailRecipient(
                user.Id,
                user.Email,
                user.EmailConfirmed && user.IsCompanyEmailVerified && !string.IsNullOrWhiteSpace(user.Email)))
            .ToArray();
    }
}
