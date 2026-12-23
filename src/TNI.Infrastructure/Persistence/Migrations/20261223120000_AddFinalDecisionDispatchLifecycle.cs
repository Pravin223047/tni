using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using TNI.Infrastructure.Persistence.Context;

namespace TNI.Infrastructure.Persistence.Migrations;

[DbContext(typeof(TNIIntelligenceDbContext))]
[Migration("20261223120000_AddFinalDecisionDispatchLifecycle")]
public sealed class AddFinalDecisionDispatchLifecycle : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>(
            name: "StartedAtUtc", table: "TniFinalDecisionJobs", type: "datetime2", nullable: true);
        migrationBuilder.AddColumn<DateTime>(
            name: "NextAttemptAtUtc", table: "TniFinalDecisionJobs", type: "datetime2", nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "LastErrorCode", table: "TniFinalDecisionJobs", type: "nvarchar(80)", maxLength: 80, nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "MessageId", table: "TniFinalDecisionJobs", type: "nvarchar(200)", maxLength: 200,
            nullable: false, defaultValue: "");
        migrationBuilder.Sql("""
            UPDATE TniFinalDecisionJobs
            SET MessageId = '<tni-final-decision-' +
                REPLACE(CONVERT(varchar(36), Id), '-', '') + '@tni-intelligence>'
            WHERE MessageId = '';
            """);
        migrationBuilder.CreateIndex(
            name: "IX_TniFinalDecisionJobs_Status_NextAttemptAtUtc_CreatedAtUtc",
            table: "TniFinalDecisionJobs",
            columns: new[] { "Status", "NextAttemptAtUtc", "CreatedAtUtc" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_TniFinalDecisionJobs_Status_NextAttemptAtUtc_CreatedAtUtc",
            table: "TniFinalDecisionJobs");
        migrationBuilder.DropColumn(name: "StartedAtUtc", table: "TniFinalDecisionJobs");
        migrationBuilder.DropColumn(name: "NextAttemptAtUtc", table: "TniFinalDecisionJobs");
        migrationBuilder.DropColumn(name: "LastErrorCode", table: "TniFinalDecisionJobs");
        migrationBuilder.DropColumn(name: "MessageId", table: "TniFinalDecisionJobs");
    }
}
