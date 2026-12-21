using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using TNI.Infrastructure.Persistence.Context;

#nullable disable

namespace TNI.Infrastructure.Persistence.Migrations;

[DbContext(typeof(TNIIntelligenceDbContext))]
[Migration("20261221170000_AddTniReportDispatchJobs")]
public partial class AddTniReportDispatchJobs : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "TniReportDispatchJobs",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AssessmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                AttemptCount = table.Column<int>(type: "int", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                NextAttemptAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                LastErrorCode = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TniReportDispatchJobs", x => x.Id);
                table.ForeignKey(
                    name: "FK_TniReportDispatchJobs_TniApplications_ApplicationId",
                    column: x => x.ApplicationId,
                    principalTable: "TniApplications",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_TniReportDispatchJobs_TniApplicationAssessments_AssessmentId",
                    column: x => x.AssessmentId,
                    principalTable: "TniApplicationAssessments",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_TniReportDispatchJobs_ApplicationId",
            table: "TniReportDispatchJobs",
            column: "ApplicationId");
        migrationBuilder.CreateIndex(
            name: "IX_TniReportDispatchJobs_AssessmentId",
            table: "TniReportDispatchJobs",
            column: "AssessmentId",
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_TniReportDispatchJobs_Status_NextAttemptAtUtc_UpdatedAtUtc",
            table: "TniReportDispatchJobs",
            columns: new[] { "Status", "NextAttemptAtUtc", "UpdatedAtUtc" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "TniReportDispatchJobs");
    }
}
