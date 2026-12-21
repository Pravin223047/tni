using Microsoft.EntityFrameworkCore;
using TNI.Application.Abstractions.Persistence;
using TNI.Domain.Entities;
using TNI.Infrastructure.Persistence.Context;
namespace TNI.Infrastructure.Persistence.Repositories;

/// <summary>
/// Entity Framework Core implementation of the TNI application repository.
/// </summary>

public sealed class TniApplicationRepository : ITniApplicationRepository
{
    private readonly TNIIntelligenceDbContext _context;
    public TniApplicationRepository(TNIIntelligenceDbContext context)
    {
        _context = context;
    }

    /// <summary>
    /// Adds a new application to the current database context.
    /// Saving is handled separately through Unit of Work.
    /// </summary>

    public async Task AddAsync(
        TniApplication application,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(application);
        await _context.Set<TniApplication>()
            .AddAsync(application, cancellationToken);
    }

    /// <summary>
    /// Retrieves an application by its unique identifier.
    /// Includes its associated documents.
    /// The entity remains tracked for subsequent updates.
    /// </summary>

    public async Task<TniApplication?> GetByIdAsync(
        Guid applicationId,
        CancellationToken cancellationToken = default)
    {
        return await _context.Set<TniApplication>()
            .Include(application => application.Documents)
            .FirstOrDefaultAsync(
                application => application.Id == applicationId,
                cancellationToken);
    }

    /// <summary>
    /// Retrieves an application using its application number.
    /// Includes its associated documents.
    /// </summary>

    public async Task<TniApplication?> GetByApplicationNumberAsync(
        string applicationNumber,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(applicationNumber);
        return await _context.Set<TniApplication>()
            .Include(application => application.Documents)
            .FirstOrDefaultAsync(
                application => application.ApplicationNumber == applicationNumber,
                cancellationToken);
    }

    /// <summary>
    /// Retrieves all applications belonging to an employee.
    /// Uses no-tracking queries for read-only listing.
    /// </summary>

    public async Task<IReadOnlyList<TniApplication>>
        GetByEmployeeUserIdAsync(
            Guid employeeUserId,
            CancellationToken cancellationToken = default)
    {
        return await _context.Set<TniApplication>()
            .AsNoTracking()
            .Where(application =>
                application.EmployeeUserId == employeeUserId)
            .OrderByDescending(application => application.CreatedAt)
            .ToListAsync(cancellationToken);
    }
}
 