using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolYar.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddParentMeetingWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Attendance",
                table: "ParentMeetingRequests",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "CancellationReasonFa",
                table: "ParentMeetingRequests",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FollowUpActionsFa",
                table: "ParentMeetingRequests",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "FollowUpDueUtc",
                table: "ParentMeetingRequests",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "FollowUpOwnerStaffId",
                table: "ParentMeetingRequests",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InternalNoteFa",
                table: "ParentMeetingRequests",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Mode",
                table: "ParentMeetingRequests",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "OutcomeFa",
                table: "ParentMeetingRequests",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReasonFa",
                table: "ParentMeetingRequests",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "RequestedByStaff",
                table: "ParentMeetingRequests",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "RequestedByUserId",
                table: "ParentMeetingRequests",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SharedSummaryFa",
                table: "ParentMeetingRequests",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ParentMeetingRequests_FollowUpOwnerStaffId",
                table: "ParentMeetingRequests",
                column: "FollowUpOwnerStaffId");

            migrationBuilder.CreateIndex(
                name: "IX_ParentMeetingRequests_SchoolId_Status_FollowUpDueUtc",
                table: "ParentMeetingRequests",
                columns: new[] { "SchoolId", "Status", "FollowUpDueUtc" });

            migrationBuilder.AddForeignKey(
                name: "FK_ParentMeetingRequests_StaffMembers_FollowUpOwnerStaffId",
                table: "ParentMeetingRequests",
                column: "FollowUpOwnerStaffId",
                principalTable: "StaffMembers",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ParentMeetingRequests_StaffMembers_FollowUpOwnerStaffId",
                table: "ParentMeetingRequests");

            migrationBuilder.DropIndex(
                name: "IX_ParentMeetingRequests_FollowUpOwnerStaffId",
                table: "ParentMeetingRequests");

            migrationBuilder.DropIndex(
                name: "IX_ParentMeetingRequests_SchoolId_Status_FollowUpDueUtc",
                table: "ParentMeetingRequests");

            migrationBuilder.DropColumn(
                name: "Attendance",
                table: "ParentMeetingRequests");

            migrationBuilder.DropColumn(
                name: "CancellationReasonFa",
                table: "ParentMeetingRequests");

            migrationBuilder.DropColumn(
                name: "FollowUpActionsFa",
                table: "ParentMeetingRequests");

            migrationBuilder.DropColumn(
                name: "FollowUpDueUtc",
                table: "ParentMeetingRequests");

            migrationBuilder.DropColumn(
                name: "FollowUpOwnerStaffId",
                table: "ParentMeetingRequests");

            migrationBuilder.DropColumn(
                name: "InternalNoteFa",
                table: "ParentMeetingRequests");

            migrationBuilder.DropColumn(
                name: "Mode",
                table: "ParentMeetingRequests");

            migrationBuilder.DropColumn(
                name: "OutcomeFa",
                table: "ParentMeetingRequests");

            migrationBuilder.DropColumn(
                name: "ReasonFa",
                table: "ParentMeetingRequests");

            migrationBuilder.DropColumn(
                name: "RequestedByStaff",
                table: "ParentMeetingRequests");

            migrationBuilder.DropColumn(
                name: "RequestedByUserId",
                table: "ParentMeetingRequests");

            migrationBuilder.DropColumn(
                name: "SharedSummaryFa",
                table: "ParentMeetingRequests");
        }
    }
}
