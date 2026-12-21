using Microsoft.EntityFrameworkCore;

using TNI.Application.Abstractions.Persistence;

using TNI.Domain.Entities;

using TNI.Infrastructure.Persistence.Context;

namespace TNI.Infrastructure.Persistence.Repositories;

public sealed class TniApplicationReportRepository

    : ITniApplicationReportRepository

{

    private readonly TNIIntelligenceDbContext _context;

    public TniApplicationReportRepository(

        TNIIntelligenceDbContext context)

    {

        _context = context;

    }

    public async Task AddAsync(

        TniApplicationReport report,

        CancellationToken cancellationToken = default)

    {

        ArgumentNullException.ThrowIfNull(report);

        await _context.TniApplicationReports.AddAsync(

            report,

            cancellationToken);

    }

    public async Task<TniApplicationReport?> GetByIdAsync(

        Guid reportId,

        CancellationToken cancellationToken = default)

    {

        if (reportId == Guid.Empty)

        {

            throw new ArgumentException(

                "A valid report ID is required.",

                nameof(reportId));

        }

        return await _context.TniApplicationReports

            .AsNoTracking()

            .FirstOrDefaultAsync(

                x => x.Id == reportId,

                cancellationToken);

    }

    public async Task<IReadOnlyList<TniApplicationReport>>

        GetByApplicationIdAsync(

            Guid applicationId,

            CancellationToken cancellationToken = default)

    {

        if (applicationId == Guid.Empty)

        {

            throw new ArgumentException(

                "A valid application ID is required.",

                nameof(applicationId));

        }

        return await _context.TniApplicationReports

            .AsNoTracking()

            .Where(x => x.ApplicationId == applicationId)

            .OrderByDescending(x => x.GeneratedAt)

            .ToListAsync(cancellationToken);

    }

    public async Task<IReadOnlyList<TniApplicationReport>>

        GetByAssessmentIdAsync(

            Guid assessmentId,

            CancellationToken cancellationToken = default)

    {

        if (assessmentId == Guid.Empty)

        {

            throw new ArgumentException(

                "A valid assessment ID is required.",

                nameof(assessmentId));

        }

        return await _context.TniApplicationReports

            .AsNoTracking()

            .Where(x => x.AssessmentId == assessmentId)

            .OrderByDescending(x => x.GeneratedAt)

            .ToListAsync(cancellationToken);

    }

}
