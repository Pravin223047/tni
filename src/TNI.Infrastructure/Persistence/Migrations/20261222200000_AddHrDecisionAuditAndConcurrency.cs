using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using TNI.Infrastructure.Persistence.Context;

#nullable disable
namespace TNI.Infrastructure.Persistence.Migrations;

[DbContext(typeof(TNIIntelligenceDbContext))]
[Migration("20261222200000_AddHrDecisionAuditAndConcurrency")]
public partial class AddHrDecisionAuditAndConcurrency : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<byte[]>(
            name: "RowVersion", table: "TniApplications", type: "rowversion", rowVersion: true, nullable: false);
        migrationBuilder.CreateTable(
            name: "TniApplicationWorkflowEvents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EventType = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                FromStatus = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                ToStatus = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                ActorRole = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                Remarks = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                CorrelationId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
            }, constraints: table => table.PrimaryKey("PK_TniApplicationWorkflowEvents", x => x.Id));
        migrationBuilder.CreateIndex(name: "IX_TniApplicationWorkflowEvents_ApplicationId_OccurredAtUtc",
            table: "TniApplicationWorkflowEvents", columns: new[] { "ApplicationId", "OccurredAtUtc" });
        migrationBuilder.CreateIndex(name: "IX_TniApplicationWorkflowEvents_ActorUserId",
            table: "TniApplicationWorkflowEvents", column: "ActorUserId");
        migrationBuilder.CreateTable(
            name: "TniDecisionIdempotencies",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                IdempotencyKey = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RequestHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                HttpStatusCode = table.Column<int>(type: "int", nullable: false),
                ResponseJson = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
            }, constraints: table => table.PrimaryKey("PK_TniDecisionIdempotencies", x => x.Id));
        migrationBuilder.CreateIndex(name: "IX_TniDecisionIdempotencies_ApplicationId_IdempotencyKey",
            table: "TniDecisionIdempotencies", columns: new[] { "ApplicationId", "IdempotencyKey" }, unique: true);
        migrationBuilder.CreateTable(
            name: "TniFinalDecisionJobs",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                DecisionType = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                AttemptCount = table.Column<int>(type: "int", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
            }, constraints: table => table.PrimaryKey("PK_TniFinalDecisionJobs", x => x.Id));
        migrationBuilder.CreateIndex(name: "IX_TniFinalDecisionJobs_ApplicationId_CreatedAtUtc",
            table: "TniFinalDecisionJobs", columns: new[] { "ApplicationId", "CreatedAtUtc" });
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("TniFinalDecisionJobs");
        migrationBuilder.DropTable("TniDecisionIdempotencies");
        migrationBuilder.DropTable("TniApplicationWorkflowEvents");
        migrationBuilder.DropColumn("RowVersion", "TniApplications");
    }
}
