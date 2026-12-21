namespace TNI.Application.Abstractions.Persistence;

/// <summary>
/// Defines a contract for committing changes to the database context, ensuring that all operations are executed within a single transaction.
/// </summary>

public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    Task ExecuteInTransactionAsync(Func<CancellationToken, Task> operation, CancellationToken cancellationToken = default);
}