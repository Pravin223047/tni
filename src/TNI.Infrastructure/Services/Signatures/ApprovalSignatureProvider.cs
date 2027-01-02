using Microsoft.EntityFrameworkCore;
using TNI.Application.Abstractions.Signatures;
using TNI.Infrastructure.Persistence.Context;

namespace TNI.Infrastructure.Services.Signatures;

public sealed class ApprovalSignatureProvider(TNIIntelligenceDbContext db)
    : IApprovalSignatureProvider
{
    public async Task<byte[]?> GetApprovalSignatureAsync(CancellationToken cancellationToken = default)
    {
        var bytes = await db.TniApprovalSignatures.AsNoTracking()
            .Where(x => x.Id == 1)
            .Select(x => x.ImageBytes)
            .SingleOrDefaultAsync(cancellationToken);
        return bytes is { Length: > 0 } ? bytes : null;
    }
}
