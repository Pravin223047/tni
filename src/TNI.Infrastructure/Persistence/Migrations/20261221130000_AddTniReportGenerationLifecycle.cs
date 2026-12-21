using System;
using Microsoft.EntityFrameworkCore.Migrations;
#nullable disable
namespace TNI.Infrastructure.Persistence.Migrations;
public partial class AddTniReportGenerationLifecycle : Migration
{
 protected override void Up(MigrationBuilder m)
 {
  m.CreateTable(name: "TniReportGenerations", columns: table => new
  {
   Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
   ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
   AssessmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
   ReportType = table.Column<int>(type: "int", nullable: false),
   Status = table.Column<int>(type: "int", nullable: false),
   AttemptCount = table.Column<int>(type: "int", nullable: false),
   CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
   UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
   CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
   LastErrorCode = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true)
  }, constraints: table => { table.PrimaryKey("PK_TniReportGenerations", x => x.Id); table.ForeignKey("FK_TniReportGenerations_TniApplications_ApplicationId", x => x.ApplicationId, "TniApplications", "Id", onDelete: ReferentialAction.Restrict); table.ForeignKey("FK_TniReportGenerations_TniApplicationAssessments_AssessmentId", x => x.AssessmentId, "TniApplicationAssessments", "Id", onDelete: ReferentialAction.Restrict); });
  m.CreateIndex("IX_TniReportGenerations_AssessmentId_ReportType", "TniReportGenerations", new[] { "AssessmentId", "ReportType" }, unique: true);
  m.CreateIndex("IX_TniReportGenerations_ApplicationId", "TniReportGenerations", "ApplicationId");
  m.CreateIndex("IX_TniReportGenerations_Status_UpdatedAtUtc", "TniReportGenerations", new[] { "Status", "UpdatedAtUtc" });
 }
 protected override void Down(MigrationBuilder m) => m.DropTable("TniReportGenerations");
}
