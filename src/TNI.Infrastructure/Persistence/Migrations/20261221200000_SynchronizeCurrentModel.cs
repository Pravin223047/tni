using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TNI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SynchronizeCurrentModel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TniReportEmailDeliveries_ReportId_RecipientEmail_RecipientUserId",
                table: "TniReportEmailDeliveries");

            migrationBuilder.CreateIndex(
                name: "IX_TniReportEmailDeliveries_ReportId_RecipientEmail_RecipientUserId",
                table: "TniReportEmailDeliveries",
                columns: new[] { "ReportId", "RecipientEmail", "RecipientUserId" },
                unique: true,
                filter: "[RecipientUserId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TniReportEmailDeliveries_ReportId_RecipientEmail_RecipientUserId",
                table: "TniReportEmailDeliveries");

            migrationBuilder.CreateIndex(
                name: "IX_TniReportEmailDeliveries_ReportId_RecipientEmail_RecipientUserId",
                table: "TniReportEmailDeliveries",
                columns: new[] { "ReportId", "RecipientEmail", "RecipientUserId" },
                unique: true);
        }
    }
}
