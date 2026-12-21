using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TNI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTniApplicationAssessments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TniApplicationAssessments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssessmentJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ExtractionReferencesJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    EvidenceFingerprint = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    PolicyVersion = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    AssessedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TniApplicationAssessments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TniApplicationAssessments_TniApplications_ApplicationId",
                        column: x => x.ApplicationId,
                        principalTable: "TniApplications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TniApplicationAssessments_ApplicationId_AssessedAt",
                table: "TniApplicationAssessments",
                columns: new[] { "ApplicationId", "AssessedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_TniApplicationAssessments_ApplicationId_EvidenceFingerprint_PolicyVersion",
                table: "TniApplicationAssessments",
                columns: new[] { "ApplicationId", "EvidenceFingerprint", "PolicyVersion" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TniApplicationAssessments");
        }
    }
}
