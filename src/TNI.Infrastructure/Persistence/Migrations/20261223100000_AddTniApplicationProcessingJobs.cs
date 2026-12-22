using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using TNI.Infrastructure.Persistence.Context;

#nullable disable
namespace TNI.Infrastructure.Persistence.Migrations;

[DbContext(typeof(TNIIntelligenceDbContext))]
[Migration("20261223100000_AddTniApplicationProcessingJobs")]
public partial class AddTniApplicationProcessingJobs : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(name: "TniApplicationProcessingJobs", columns: table => new
        {
            Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
            ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
            IdempotencyKey = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
            Status = table.Column<int>(type: "int", nullable: false),
            AttemptCount = table.Column<int>(type: "int", nullable: false),
            MaxAttempts = table.Column<int>(type: "int", nullable: false),
            CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
            UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
            NextAttemptAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
            LeaseExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
            LeaseToken = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
            CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
            LastErrorCode = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true)
        }, constraints: table =>
        {
            table.PrimaryKey("PK_TniApplicationProcessingJobs", x => x.Id);
            table.ForeignKey("FK_TniApplicationProcessingJobs_TniApplications_ApplicationId", x => x.ApplicationId,
                "TniApplications", "Id", onDelete: ReferentialAction.Restrict);
        });
        migrationBuilder.CreateIndex(name: "IX_TniApplicationProcessingJobs_ApplicationId", table: "TniApplicationProcessingJobs", column: "ApplicationId");
        migrationBuilder.CreateIndex(name: "IX_TniApplicationProcessingJobs_IdempotencyKey", table: "TniApplicationProcessingJobs", column: "IdempotencyKey", unique: true);
        migrationBuilder.CreateIndex(name: "IX_TniApplicationProcessingJobs_Status_NextAttemptAtUtc_LeaseExpiresAtUtc_CreatedAtUtc",
            table: "TniApplicationProcessingJobs", columns: new[] { "Status", "NextAttemptAtUtc", "LeaseExpiresAtUtc", "CreatedAtUtc" });
    }
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable(name: "TniApplicationProcessingJobs");
}
