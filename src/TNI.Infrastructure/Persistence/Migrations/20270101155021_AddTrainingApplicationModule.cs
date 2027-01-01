using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TNI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTrainingApplicationModule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TrainingApplications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ApplicationNumber = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Sponsorship = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    Mode = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    PriorityDays = table.Column<int>(type: "int", nullable: false),
                    CertificationType = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    CertificationName = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    Subtopic = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    Objective = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    NeedForTraining = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    BusinessJustification = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    BusinessPoc = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    Cost = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CostOfCertification = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    AreaOfImprovement = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    CurrentProficiency = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    ExpectedProficiency = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    TotalEstimatedCost = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    AiSummary = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    AiRecommendation = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    AiConcerns = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    AiAnalyzedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    HrRemarks = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    ReviewedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReviewedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    SponsorshipReference = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: true),
                    SponsorshipGeneratedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LinkedClaimApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrainingApplications", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TrainingApplicationEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TrainingApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventType = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    FromStatus = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ToStatus = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ActorRole = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Remarks = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrainingApplicationEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TrainingApplicationEvents_TrainingApplications_TrainingApplicationId",
                        column: x => x.TrainingApplicationId,
                        principalTable: "TrainingApplications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TrainingParticipants",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TrainingApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    EmployeeId = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    CertificationName = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    CurrentSkill = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    CostPerParticipant = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    IsCostIncluded = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrainingParticipants", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TrainingParticipants_TrainingApplications_TrainingApplicationId",
                        column: x => x.TrainingApplicationId,
                        principalTable: "TrainingApplications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TrainingApplicationEvents_TrainingApplicationId_OccurredAtUtc",
                table: "TrainingApplicationEvents",
                columns: new[] { "TrainingApplicationId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_TrainingApplications_ApplicationNumber",
                table: "TrainingApplications",
                column: "ApplicationNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TrainingApplications_EmployeeUserId_Status",
                table: "TrainingApplications",
                columns: new[] { "EmployeeUserId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_TrainingApplications_Status",
                table: "TrainingApplications",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_TrainingParticipants_TrainingApplicationId",
                table: "TrainingParticipants",
                column: "TrainingApplicationId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TrainingApplicationEvents");

            migrationBuilder.DropTable(
                name: "TrainingParticipants");

            migrationBuilder.DropTable(
                name: "TrainingApplications");
        }
    }
}
