using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolYar.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMeetingLifecycleDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ActualEndUtc",
                table: "ParentMeetingRequests",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ActualStartUtc",
                table: "ParentMeetingRequests",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MinutesAgreementsFa",
                table: "ParentMeetingRequests",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MinutesDecisionsFa",
                table: "ParentMeetingRequests",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MinutesIssuesFa",
                table: "ParentMeetingRequests",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MinutesLastRevisionReasonFa",
                table: "ParentMeetingRequests",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "MinutesRecordedAtUtc",
                table: "ParentMeetingRequests",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "MinutesRecordedByUserId",
                table: "ParentMeetingRequests",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MinutesRevisionCount",
                table: "ParentMeetingRequests",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "MinutesSuggestionsFa",
                table: "ParentMeetingRequests",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MinutesTopicsFa",
                table: "ParentMeetingRequests",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ParentAttendance",
                table: "ParentMeetingRequests",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "StudentAttendance",
                table: "ParentMeetingRequests",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "TeacherAttendance",
                table: "ParentMeetingRequests",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "TitleFa",
                table: "ParentMeetingRequests",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ActualEndUtc",
                table: "ParentMeetingRequests");

            migrationBuilder.DropColumn(
                name: "ActualStartUtc",
                table: "ParentMeetingRequests");

            migrationBuilder.DropColumn(
                name: "MinutesAgreementsFa",
                table: "ParentMeetingRequests");

            migrationBuilder.DropColumn(
                name: "MinutesDecisionsFa",
                table: "ParentMeetingRequests");

            migrationBuilder.DropColumn(
                name: "MinutesIssuesFa",
                table: "ParentMeetingRequests");

            migrationBuilder.DropColumn(
                name: "MinutesLastRevisionReasonFa",
                table: "ParentMeetingRequests");

            migrationBuilder.DropColumn(
                name: "MinutesRecordedAtUtc",
                table: "ParentMeetingRequests");

            migrationBuilder.DropColumn(
                name: "MinutesRecordedByUserId",
                table: "ParentMeetingRequests");

            migrationBuilder.DropColumn(
                name: "MinutesRevisionCount",
                table: "ParentMeetingRequests");

            migrationBuilder.DropColumn(
                name: "MinutesSuggestionsFa",
                table: "ParentMeetingRequests");

            migrationBuilder.DropColumn(
                name: "MinutesTopicsFa",
                table: "ParentMeetingRequests");

            migrationBuilder.DropColumn(
                name: "ParentAttendance",
                table: "ParentMeetingRequests");

            migrationBuilder.DropColumn(
                name: "StudentAttendance",
                table: "ParentMeetingRequests");

            migrationBuilder.DropColumn(
                name: "TeacherAttendance",
                table: "ParentMeetingRequests");

            migrationBuilder.DropColumn(
                name: "TitleFa",
                table: "ParentMeetingRequests");
        }
    }
}
