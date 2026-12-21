using Microsoft.EntityFrameworkCore;

using TNI.Application.Abstractions.Persistence;

using TNI.Infrastructure.Persistence.Context;

namespace TNI.Infrastructure.Persistence;

public sealed class UnitOfWork : IUnitOfWork

{

    private readonly TNIIntelligenceDbContext _dbContext;

    public UnitOfWork(TNIIntelligenceDbContext dbContext)

    {

        _dbContext = dbContext;

    }

    public async Task<int> SaveChangesAsync(

        CancellationToken cancellationToken = default)

    {

        return await _dbContext.SaveChangesAsync(cancellationToken);

    }

    public async Task ExecuteInTransactionAsync(

        Func<CancellationToken, Task> operation,

        CancellationToken cancellationToken = default)

    {

        ArgumentNullException.ThrowIfNull(operation);

        await using var transaction =

            await _dbContext.Database.BeginTransactionAsync(

                cancellationToken);

        try

        {

            await operation(cancellationToken);

            await transaction.CommitAsync(cancellationToken);

        }

        catch

        {

            await transaction.RollbackAsync(CancellationToken.None);

            throw;

        }

    }

}
 