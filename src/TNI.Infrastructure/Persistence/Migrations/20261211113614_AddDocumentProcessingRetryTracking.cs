using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TNI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDocumentProcessingRetryTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "LastFailureAt",
                table: "TniApplicationDocuments",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastFailureReason",
                table: "TniApplicationDocuments",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "NextRetryAt",
                table: "TniApplicationDocuments",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ProcessingAttemptCount",
                table: "TniApplicationDocuments",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "ProcessingStartedAt",
                table: "TniApplicationDocuments",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_TniApplicationDocuments_VerificationStatus_NextRetryAt",
                table: "TniApplicationDocuments",
                columns: new[] { "VerificationStatus", "NextRetryAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TniApplicationDocuments_VerificationStatus_NextRetryAt",
                table: "TniApplicationDocuments");

            migrationBuilder.DropColumn(
                name: "LastFailureAt",
                table: "TniApplicationDocuments");

            migrationBuilder.DropColumn(
                name: "LastFailureReason",
                table: "TniApplicationDocuments");

            migrationBuilder.DropColumn(
                name: "NextRetryAt",
                table: "TniApplicationDocuments");

            migrationBuilder.DropColumn(
                name: "ProcessingAttemptCount",
                table: "TniApplicationDocuments");

            migrationBuilder.DropColumn(
                name: "ProcessingStartedAt",
                table: "TniApplicationDocuments");
        }
    }
}
