using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using TNI.Infrastructure.Persistence.Context;

#nullable disable

namespace TNI.Infrastructure.Persistence.Migrations;

[DbContext(typeof(TNIIntelligenceDbContext))]
[Migration("20261221150000_AddTniReportEmailDeliveries")]
public partial class AddTniReportEmailDeliveries : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "TniReportEmailDeliveries",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ReportId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RecipientUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ReportType = table.Column<int>(type: "int", nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                AttemptCount = table.Column<int>(type: "int", nullable: false),
                MessageId = table.Column<string>(type: "nvarchar(180)", maxLength: 180, nullable: false),
                LastErrorCode = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                SentAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TniReportEmailDeliveries", x => x.Id);
                table.ForeignKey(
                    name: "FK_TniReportEmailDeliveries_AspNetUsers_RecipientUserId",
                    column: x => x.RecipientUserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_TniReportEmailDeliveries_TniApplicationReports_ReportId",
                    column: x => x.ReportId,
                    principalTable: "TniApplicationReports",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_TniReportEmailDeliveries_ReportId_RecipientUserId",
            table: "TniReportEmailDeliveries",
            columns: new[] { "ReportId", "RecipientUserId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_TniReportEmailDeliveries_RecipientUserId",
            table: "TniReportEmailDeliveries",
            column: "RecipientUserId");

        migrationBuilder.CreateIndex(
            name: "IX_TniReportEmailDeliveries_Status_UpdatedAtUtc",
            table: "TniReportEmailDeliveries",
            columns: new[] { "Status", "UpdatedAtUtc" });
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable(name: "TniReportEmailDeliveries");
}
