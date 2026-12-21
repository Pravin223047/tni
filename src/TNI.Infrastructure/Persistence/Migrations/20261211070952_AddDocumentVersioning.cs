using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TNI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDocumentVersioning : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TniApplicationDocuments_ApplicationId_DocumentType",
                table: "TniApplicationDocuments");

            migrationBuilder.AddColumn<bool>(
                name: "IsCurrent",
                table: "TniApplicationDocuments",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsPendingReplacement",
                table: "TniApplicationDocuments",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "ReplacedByDocumentId",
                table: "TniApplicationDocuments",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SupersededAt",
                table: "TniApplicationDocuments",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "VersionNumber",
                table: "TniApplicationDocuments",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.CreateIndex(
                name: "IX_TniApplicationDocuments_ApplicationId_DocumentType",
                table: "TniApplicationDocuments",
                columns: new[] { "ApplicationId", "DocumentType" },
                unique: true,
                filter: "[IsCurrent] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_TniApplicationDocuments_ApplicationId_DocumentType_VersionNumber",
                table: "TniApplicationDocuments",
                columns: new[] { "ApplicationId", "DocumentType", "VersionNumber" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TniApplicationDocuments_ApplicationId_DocumentType",
                table: "TniApplicationDocuments");

            migrationBuilder.DropIndex(
                name: "IX_TniApplicationDocuments_ApplicationId_DocumentType_VersionNumber",
                table: "TniApplicationDocuments");

            migrationBuilder.DropColumn(
                name: "IsCurrent",
                table: "TniApplicationDocuments");

            migrationBuilder.DropColumn(
                name: "IsPendingReplacement",
                table: "TniApplicationDocuments");

            migrationBuilder.DropColumn(
                name: "ReplacedByDocumentId",
                table: "TniApplicationDocuments");

            migrationBuilder.DropColumn(
                name: "SupersededAt",
                table: "TniApplicationDocuments");

            migrationBuilder.DropColumn(
                name: "VersionNumber",
                table: "TniApplicationDocuments");

            migrationBuilder.CreateIndex(
                name: "IX_TniApplicationDocuments_ApplicationId_DocumentType",
                table: "TniApplicationDocuments",
                columns: new[] { "ApplicationId", "DocumentType" },
                unique: true);
        }
    }
}
