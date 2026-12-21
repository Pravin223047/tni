using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TNI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTniDocumentExtractions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TniDocumentExtractions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ModelId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Content = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    FieldsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PagesJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    TablesJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    AnalyzedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TniDocumentExtractions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TniDocumentExtractions_TniApplicationDocuments_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "TniApplicationDocuments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TniDocumentExtractions_DocumentId",
                table: "TniDocumentExtractions",
                column: "DocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_TniDocumentExtractions_DocumentId_AnalyzedAt",
                table: "TniDocumentExtractions",
                columns: new[] { "DocumentId", "AnalyzedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TniDocumentExtractions");
        }
    }
}
