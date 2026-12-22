using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TNI.Infrastructure.Persistence.Migrations;

public partial class AddClaimHrDecisionFields : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "HrApprovedAmount", table: "TniApplications", type: "decimal(18,2)",
            precision: 18, scale: 2, nullable: true);
        migrationBuilder.AddColumn<int>(
            name: "RejectionDisposition", table: "TniApplications", type: "int", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "HrApprovedAmount", table: "TniApplications");
        migrationBuilder.DropColumn(name: "RejectionDisposition", table: "TniApplications");
    }
}
