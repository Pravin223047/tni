using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using TNI.Infrastructure.Persistence.Context;

namespace TNI.Infrastructure.Persistence.Migrations;

// The [DbContext]/[Migration] attributes are required: without them EF
// never discovers this migration, `dotnet ef database update` silently
// applies nothing, and every query selecting the unlock columns (HR claim
// details, processing worker) fails with "Invalid column name".
[DbContext(typeof(TNIIntelligenceDbContext))]
[Migration("20261229200000_AddPerDocumentReplacementUnlock")]
public sealed class AddPerDocumentReplacementUnlock : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>(name: "ReplacementUnlockedAtUtc", table: "TniApplicationDocuments", type: "datetime2", nullable: true);
        migrationBuilder.AddColumn<Guid>(name: "ReplacementUnlockedByUserId", table: "TniApplicationDocuments", type: "uniqueidentifier", nullable: true);
        migrationBuilder.AddColumn<string>(name: "ReplacementUnlockReason", table: "TniApplicationDocuments", type: "nvarchar(1000)", maxLength: 1000, nullable: true);
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "ReplacementUnlockReason", table: "TniApplicationDocuments");
        migrationBuilder.DropColumn(name: "ReplacementUnlockedByUserId", table: "TniApplicationDocuments");
        migrationBuilder.DropColumn(name: "ReplacementUnlockedAtUtc", table: "TniApplicationDocuments");
    }
}
