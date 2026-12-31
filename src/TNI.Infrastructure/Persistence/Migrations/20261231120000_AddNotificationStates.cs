using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TNI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddNotificationStates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TniNotificationStates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    NotificationKey = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    IsRead = table.Column<bool>(type: "bit", nullable: false),
                    IsDismissed = table.Column<bool>(type: "bit", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TniNotificationStates", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TniNotificationStates_UserId_NotificationKey",
                table: "TniNotificationStates",
                columns: new[] { "UserId", "NotificationKey" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TniNotificationStates");
        }
    }
}
