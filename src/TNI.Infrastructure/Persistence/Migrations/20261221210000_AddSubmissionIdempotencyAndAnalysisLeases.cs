using Microsoft.EntityFrameworkCore.Migrations;
#nullable disable
namespace TNI.Infrastructure.Persistence.Migrations;
public sealed partial class AddSubmissionIdempotencyAndAnalysisLeases : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(name: "IdempotencyKey", table: "TniApplications", type: "uniqueidentifier", nullable: true);
        migrationBuilder.AddColumn<string>(name: "RequestFingerprint", table: "TniApplications", type: "nvarchar(64)", maxLength: 64, nullable: true);
        migrationBuilder.AddColumn<Guid>(name: "AnalysisLeaseId", table: "TniApplicationDocuments", type: "uniqueidentifier", nullable: true);
        migrationBuilder.AddColumn<DateTime>(name: "AnalysisLeaseExpiresAtUtc", table: "TniApplicationDocuments", type: "datetime2", nullable: true);
        migrationBuilder.CreateIndex(name: "IX_TniApplications_EmployeeUserId_IdempotencyKey", table: "TniApplications", columns: new[] { "EmployeeUserId", "IdempotencyKey" }, unique: true, filter: "[IdempotencyKey] IS NOT NULL");
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(name: "IX_TniApplications_EmployeeUserId_IdempotencyKey", table: "TniApplications");
        migrationBuilder.DropColumn(name: "IdempotencyKey", table: "TniApplications");
        migrationBuilder.DropColumn(name: "RequestFingerprint", table: "TniApplications");
        migrationBuilder.DropColumn(name: "AnalysisLeaseId", table: "TniApplicationDocuments");
        migrationBuilder.DropColumn(name: "AnalysisLeaseExpiresAtUtc", table: "TniApplicationDocuments");
    }
}
