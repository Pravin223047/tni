using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using TNI.Infrastructure.Persistence.Context;

#nullable disable

namespace TNI.Infrastructure.Persistence.Migrations;

[DbContext(typeof(TNIIntelligenceDbContext))]
[Migration("20261221190000_HrReportEmailRecipient")]
public partial class HrReportEmailRecipient : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "RecipientEmail",
            table: "TniReportEmailDeliveries",
            type: "nvarchar(256)",
            maxLength: 256,
            nullable: true);

        // Preserve existing delivery audit records by copying the address from Identity.
        migrationBuilder.Sql(@"
UPDATE d
SET RecipientEmail = LOWER(COALESCE(NULLIF(LTRIM(RTRIM(u.Email)), ''),
    CONCAT('legacy-', CONVERT(nvarchar(36), d.RecipientUserId), '@invalid.local')))
FROM TniReportEmailDeliveries AS d
LEFT JOIN AspNetUsers AS u ON u.Id = d.RecipientUserId;");

        migrationBuilder.AlterColumn<string>(
            name: "RecipientEmail",
            table: "TniReportEmailDeliveries",
            type: "nvarchar(256)",
            maxLength: 256,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "nvarchar(256)",
            oldMaxLength: 256,
            oldNullable: true);

        migrationBuilder.AlterColumn<Guid>(
            name: "RecipientUserId",
            table: "TniReportEmailDeliveries",
            type: "uniqueidentifier",
            nullable: true,
            oldClrType: typeof(Guid),
            oldType: "uniqueidentifier");

        migrationBuilder.DropIndex(
            name: "IX_TniReportEmailDeliveries_ReportId_RecipientUserId",
            table: "TniReportEmailDeliveries");

        migrationBuilder.CreateIndex(
            name: "IX_TniReportEmailDeliveries_ReportId_RecipientEmail_RecipientUserId",
            table: "TniReportEmailDeliveries",
            columns: new[] { "ReportId", "RecipientEmail", "RecipientUserId" },
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_TniReportEmailDeliveries_ReportId_RecipientEmail_RecipientUserId",
            table: "TniReportEmailDeliveries");

        // External-address rows cannot be represented by the previous required Identity FK.
        migrationBuilder.Sql("DELETE FROM TniReportEmailDeliveries WHERE RecipientUserId IS NULL;");

        migrationBuilder.AlterColumn<Guid>(
            name: "RecipientUserId",
            table: "TniReportEmailDeliveries",
            type: "uniqueidentifier",
            nullable: false,
            oldClrType: typeof(Guid),
            oldType: "uniqueidentifier",
            oldNullable: true);

        migrationBuilder.DropColumn(
            name: "RecipientEmail",
            table: "TniReportEmailDeliveries");

        migrationBuilder.CreateIndex(
            name: "IX_TniReportEmailDeliveries_ReportId_RecipientUserId",
            table: "TniReportEmailDeliveries",
            columns: new[] { "ReportId", "RecipientUserId" },
            unique: true);
    }
}
