using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TNI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSponsorshipAcknowledgementAndApprovalSignature : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Designation",
                table: "TrainingApplications",
                type: "nvarchar(250)",
                maxLength: 250,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Location",
                table: "TrainingApplications",
                type: "nvarchar(250)",
                maxLength: 250,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "SponsorshipAcknowledgedAt",
                table: "TrainingApplications",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SponsorshipAcknowledgementMessageId",
                table: "TrainingApplications",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SponsorshipAcknowledgementMethod",
                table: "TrainingApplications",
                type: "nvarchar(250)",
                maxLength: 250,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SponsorshipCancellationReason",
                table: "TrainingApplications",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SponsorshipCancelledAt",
                table: "TrainingApplications",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SponsorshipExpiresAt",
                table: "TrainingApplications",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "TniApprovalSignatures",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    ImageBytes = table.Column<byte[]>(type: "varbinary(max)", nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    FileName = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: false),
                    Sha256 = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    UploadedByEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    UploadedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TniApprovalSignatures", x => x.Id);
                });

            // Existing issued sponsorships get the same 60-day active
            // period from their original date of issue.
            migrationBuilder.Sql(
                "UPDATE [TrainingApplications] SET [SponsorshipExpiresAt] = DATEADD(day, 60, [SponsorshipGeneratedAt]) " +
                "WHERE [Status] = 4 AND [SponsorshipGeneratedAt] IS NOT NULL AND [SponsorshipExpiresAt] IS NULL;");

            migrationBuilder.CreateIndex(
                name: "IX_TrainingApplications_Status_SponsorshipExpiresAt",
                table: "TrainingApplications",
                columns: new[] { "Status", "SponsorshipExpiresAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TniApprovalSignatures");

            migrationBuilder.DropIndex(
                name: "IX_TrainingApplications_Status_SponsorshipExpiresAt",
                table: "TrainingApplications");

            migrationBuilder.DropColumn(
                name: "Designation",
                table: "TrainingApplications");

            migrationBuilder.DropColumn(
                name: "Location",
                table: "TrainingApplications");

            migrationBuilder.DropColumn(
                name: "SponsorshipAcknowledgedAt",
                table: "TrainingApplications");

            migrationBuilder.DropColumn(
                name: "SponsorshipAcknowledgementMessageId",
                table: "TrainingApplications");

            migrationBuilder.DropColumn(
                name: "SponsorshipAcknowledgementMethod",
                table: "TrainingApplications");

            migrationBuilder.DropColumn(
                name: "SponsorshipCancellationReason",
                table: "TrainingApplications");

            migrationBuilder.DropColumn(
                name: "SponsorshipCancelledAt",
                table: "TrainingApplications");

            migrationBuilder.DropColumn(
                name: "SponsorshipExpiresAt",
                table: "TrainingApplications");
        }
    }
}
