using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TNI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTniSemanticDocumentExtractions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TniSemanticDocumentExtractions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ExtractionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DocumentType = table.Column<int>(type: "int", nullable: false),
                    ProviderName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ModelId = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    FieldsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    OverallConfidence = table.Column<double>(type: "float", nullable: true),
                    AnalyzedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TniSemanticDocumentExtractions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TniSemanticDocumentExtractions_TniDocumentExtractions_ExtractionId",
                        column: x => x.ExtractionId,
                        principalTable: "TniDocumentExtractions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TniSemanticDocumentExtractions_ExtractionId",
                table: "TniSemanticDocumentExtractions",
                column: "ExtractionId");

            migrationBuilder.CreateIndex(
                name: "IX_TniSemanticDocumentExtractions_ExtractionId_AnalyzedAt",
                table: "TniSemanticDocumentExtractions",
                columns: new[] { "ExtractionId", "AnalyzedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TniSemanticDocumentExtractions");
        }
    }
}
