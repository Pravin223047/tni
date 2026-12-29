using Microsoft.EntityFrameworkCore.Migrations;
#nullable disable
namespace TNI.Infrastructure.Persistence.Migrations;
public partial class AddPerDocumentReplacementUnlock : Migration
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
