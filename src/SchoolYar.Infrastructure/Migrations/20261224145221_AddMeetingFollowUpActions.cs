using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolYar.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMeetingFollowUpActions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MeetingFollowUpActions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MeetingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TitleFa = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    DescriptionFa = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Priority = table.Column<int>(type: "int", nullable: false),
                    DueAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    OwnerKind = table.Column<int>(type: "int", nullable: false),
                    OwnerStaffId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OwnerGuardianId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OwnerStudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ResultFa = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    EvidenceFa = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    SubmittedForApprovalAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReviewedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReviewedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReviewNoteFa = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    RevisionReasonFa = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CancellationReasonFa = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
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
                    table.PrimaryKey("PK_MeetingFollowUpActions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MeetingFollowUpActions_Guardians_OwnerGuardianId",
                        column: x => x.OwnerGuardianId,
                        principalTable: "Guardians",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_MeetingFollowUpActions_ParentMeetingRequests_MeetingId",
                        column: x => x.MeetingId,
                        principalTable: "ParentMeetingRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MeetingFollowUpActions_StaffMembers_OwnerStaffId",
                        column: x => x.OwnerStaffId,
                        principalTable: "StaffMembers",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_MeetingFollowUpActions_Students_OwnerStudentId",
                        column: x => x.OwnerStudentId,
                        principalTable: "Students",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_MeetingFollowUpActions_MeetingId",
                table: "MeetingFollowUpActions",
                column: "MeetingId");

            migrationBuilder.CreateIndex(
                name: "IX_MeetingFollowUpActions_OwnerGuardianId",
                table: "MeetingFollowUpActions",
                column: "OwnerGuardianId");

            migrationBuilder.CreateIndex(
                name: "IX_MeetingFollowUpActions_OwnerStaffId",
                table: "MeetingFollowUpActions",
                column: "OwnerStaffId");

            migrationBuilder.CreateIndex(
                name: "IX_MeetingFollowUpActions_OwnerStudentId",
                table: "MeetingFollowUpActions",
                column: "OwnerStudentId");

            migrationBuilder.CreateIndex(
                name: "IX_MeetingFollowUpActions_SchoolId_MeetingId_Status",
                table: "MeetingFollowUpActions",
                columns: new[] { "SchoolId", "MeetingId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_MeetingFollowUpActions_SchoolId_Status_DueAtUtc",
                table: "MeetingFollowUpActions",
                columns: new[] { "SchoolId", "Status", "DueAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MeetingFollowUpActions");
        }
    }
}
