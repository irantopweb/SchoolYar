using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolYar.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddAdmissionDecisionConditions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FamilyNotesFa",
                table: "AdmissionDecisions",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "MinScoreWaived",
                table: "AdmissionDecisions",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "AllowMinScoreWaiver",
                table: "AdmissionAssessmentPolicies",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "AdmissionDecisionConditions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AdmissionDecisionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AdmissionRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TitleFa = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    DescriptionFa = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    DeadlineUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ResponsibleUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IsRequired = table.Column<bool>(type: "bit", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    FulfilledAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FulfilledByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    VerifiedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    VerifiedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    VerificationNotesFa = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    DeletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeletedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AdmissionDecisionConditions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AdmissionDecisionConditions_AdmissionDecisions_AdmissionDecisionId",
                        column: x => x.AdmissionDecisionId,
                        principalTable: "AdmissionDecisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AdmissionDecisionConditions_AdmissionRequests_AdmissionRequestId",
                        column: x => x.AdmissionRequestId,
                        principalTable: "AdmissionRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionDecisionConditions_AdmissionDecisionId",
                table: "AdmissionDecisionConditions",
                column: "AdmissionDecisionId");

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionDecisionConditions_AdmissionRequestId",
                table: "AdmissionDecisionConditions",
                column: "AdmissionRequestId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AdmissionDecisionConditions");

            migrationBuilder.DropColumn(
                name: "FamilyNotesFa",
                table: "AdmissionDecisions");

            migrationBuilder.DropColumn(
                name: "MinScoreWaived",
                table: "AdmissionDecisions");

            migrationBuilder.DropColumn(
                name: "AllowMinScoreWaiver",
                table: "AdmissionAssessmentPolicies");
        }
    }
}
