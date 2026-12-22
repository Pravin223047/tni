using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TNI.Domain.Entities;
using TNI.Infrastructure.Persistence.Context;
using TNI.Infrastructure.Persistence.Repositories;

namespace TNI.Infrastructure.Tests.Persistence;

public sealed class TniApplicationWorkflowEventWriterTests
{
    [Fact]
    public async Task AddAsync_PersistsSystemActorCorrelationAndDocumentDetails()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<TNIIntelligenceDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var db = new TNIIntelligenceDbContext(options);
        await db.Database.EnsureCreatedAsync();

        var workflowEvent = TniApplicationWorkflowEvent.CreateSystemProcessingEvent(
            Guid.NewGuid(), "DocumentReviewRequired", "Submitted", "DocumentReviewRequired",
            "corr-review-001", "DocumentType=BankStatement;DocumentId=22222222-2222-2222-2222-222222222222");
        var writer = new TniApplicationWorkflowEventWriter(db);
        await writer.AddAsync(workflowEvent);

        var persisted = await db.TniApplicationWorkflowEvents.AsNoTracking().SingleAsync();
        Assert.Equal("System", persisted.ActorRole);
        Assert.Null(persisted.ActorUserId);
        Assert.Equal("corr-review-001", persisted.CorrelationId);
        Assert.Contains("DocumentType=BankStatement", persisted.Remarks);
        Assert.Equal("DocumentReviewRequired", persisted.EventType);
    }
}
