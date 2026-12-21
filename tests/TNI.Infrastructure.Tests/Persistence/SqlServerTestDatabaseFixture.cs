using Microsoft.EntityFrameworkCore;

using TNI.Infrastructure.Persistence.Context;

namespace TNI.Infrastructure.Tests.Persistence;

/// <summary>

/// Provides an isolated SQL Server database for integration tests.

/// Uses the existing local SQL Server Express instance.

/// </summary>

public sealed class SqlServerTestDatabaseFixture : IAsyncDisposable

{

    private const string DefaultConnectionString =

        "Server=(local)\\SQLEXPRESS;" +

        "Database=TNIIntelligenceConcurrencyTestDb;" +

        "Trusted_Connection=True;" +

        "TrustServerCertificate=True;" +

        "MultipleActiveResultSets=True;";

    private readonly DbContextOptions<TNIIntelligenceDbContext> _options;

    public SqlServerTestDatabaseFixture()

    {

        var connectionString =

            Environment.GetEnvironmentVariable(

                "TNI_SQLSERVER_TEST_CONNECTION")

            ?? DefaultConnectionString;

        _options =

            new DbContextOptionsBuilder<TNIIntelligenceDbContext>()

                .UseSqlServer(

                    connectionString,

                    sqlOptions =>

                    {

                        sqlOptions.MigrationsAssembly(

                            typeof(TNIIntelligenceDbContext)

                                .Assembly.FullName);

                    })

                .Options;

    }

    /// <summary>

    /// Creates a new independent DbContext.

    /// Each concurrent operation must use its own context.

    /// </summary>

    public TNIIntelligenceDbContext CreateContext()

    {

        return new TNIIntelligenceDbContext(_options);

    }

    /// <summary>

    /// Applies existing EF Core migrations to the test database.

    /// </summary>

    public async Task InitializeAsync(

        CancellationToken cancellationToken = default)

    {

        await using var context = CreateContext();

        await context.Database.MigrateAsync(cancellationToken);

    }

    public ValueTask DisposeAsync()

    {

        // Intentionally do not delete the test database.

        return ValueTask.CompletedTask;

    }

}
 