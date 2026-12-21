using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TNI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTniNormalizedDocumentExtractions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TniNormalizedDocumentExtractions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ExtractionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DocumentType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    NormalizedDataJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    MissingFieldsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    OverallConfidence = table.Column<double>(type: "float", nullable: true),
                    NormalizedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TniNormalizedDocumentExtractions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TniNormalizedDocumentExtractions_TniDocumentExtractions_ExtractionId",
                        column: x => x.ExtractionId,
                        principalTable: "TniDocumentExtractions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TniNormalizedDocumentExtractions_ExtractionId",
                table: "TniNormalizedDocumentExtractions",
                column: "ExtractionId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TniNormalizedDocumentExtractions_NormalizedAt",
                table: "TniNormalizedDocumentExtractions",
                column: "NormalizedAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TniNormalizedDocumentExtractions");
        }
    }
}
