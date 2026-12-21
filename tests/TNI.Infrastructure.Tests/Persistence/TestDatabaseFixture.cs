using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TNI.Infrastructure.Persistence.Context;
namespace TNI.Infrastructure.Tests.Persistence;
/// <summary>
/// Provides an isolated SQLite in-memory database
/// for infrastructure integration tests.
/// </summary>
public sealed class TestDatabaseFixture : IAsyncDisposable
{
    private readonly SqliteConnection _connection;
    public TNIIntelligenceDbContext Context { get; }
    public TestDatabaseFixture()
    {
        _connection = new SqliteConnection(
            "Data Source=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<TNIIntelligenceDbContext>()
            .UseSqlite(_connection)
            .Options;
        Context = new TNIIntelligenceDbContext(options);
        Context.Database.EnsureCreated();
    }

    public async ValueTask DisposeAsync()
    {
        await Context.DisposeAsync();
        await _connection.DisposeAsync();
    }
}
 