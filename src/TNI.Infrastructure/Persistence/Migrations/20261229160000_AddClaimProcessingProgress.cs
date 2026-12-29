using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using TNI.Infrastructure.Persistence.Context;

namespace TNI.Infrastructure.Persistence.Migrations;

[DbContext(typeof(TNIIntelligenceDbContext))]
[Migration("20261229160000_AddClaimProcessingProgress")]
public sealed class AddClaimProcessingProgress : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(name: "ProgressPercent", table: "TniApplicationProcessingJobs", type: "int", nullable: false, defaultValue: 0);
        migrationBuilder.AddColumn<string>(name: "ProgressStage", table: "TniApplicationProcessingJobs", type: "nvarchar(80)", maxLength: 80, nullable: false, defaultValue: "Queued");
        migrationBuilder.AddColumn<string>(name: "ProgressMessage", table: "TniApplicationProcessingJobs", type: "nvarchar(300)", maxLength: 300, nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "ProgressPercent", table: "TniApplicationProcessingJobs");
        migrationBuilder.DropColumn(name: "ProgressStage", table: "TniApplicationProcessingJobs");
        migrationBuilder.DropColumn(name: "ProgressMessage", table: "TniApplicationProcessingJobs");
    }
}
