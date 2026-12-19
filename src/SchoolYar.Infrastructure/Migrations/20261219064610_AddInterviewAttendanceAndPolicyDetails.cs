using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolYar.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddInterviewAttendanceAndPolicyDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AbsenceReasonFa",
                table: "AdmissionInterviewSessions",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ActualEndUtc",
                table: "AdmissionInterviewSessions",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ActualStartUtc",
                table: "AdmissionInterviewSessions",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FamilyNotesFa",
                table: "AdmissionInterviewSessions",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsJustifiedAbsence",
                table: "AdmissionInterviewSessions",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "StaffNotesFa",
                table: "AdmissionInterviewSessions",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "OverallScore",
                table: "AdmissionInterviewEvaluations",
                type: "decimal(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DescriptionFa",
                table: "AdmissionAssessmentPolicies",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MinFinalScore",
                table: "AdmissionAssessmentPolicies",
                type: "decimal(18,2)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AbsenceReasonFa",
                table: "AdmissionInterviewSessions");

            migrationBuilder.DropColumn(
                name: "ActualEndUtc",
                table: "AdmissionInterviewSessions");

            migrationBuilder.DropColumn(
                name: "ActualStartUtc",
                table: "AdmissionInterviewSessions");

            migrationBuilder.DropColumn(
                name: "FamilyNotesFa",
                table: "AdmissionInterviewSessions");

            migrationBuilder.DropColumn(
                name: "IsJustifiedAbsence",
                table: "AdmissionInterviewSessions");

            migrationBuilder.DropColumn(
                name: "StaffNotesFa",
                table: "AdmissionInterviewSessions");

            migrationBuilder.DropColumn(
                name: "OverallScore",
                table: "AdmissionInterviewEvaluations");

            migrationBuilder.DropColumn(
                name: "DescriptionFa",
                table: "AdmissionAssessmentPolicies");

            migrationBuilder.DropColumn(
                name: "MinFinalScore",
                table: "AdmissionAssessmentPolicies");
        }
    }
}
