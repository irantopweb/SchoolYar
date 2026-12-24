using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolYar.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCounselingModule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CounselingReferrals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AcademicYearId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReferenceNumber = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    TitleFa = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Category = table.Column<int>(type: "int", nullable: false),
                    DescriptionFa = table.Column<string>(type: "nvarchar(3000)", maxLength: 3000, nullable: true),
                    Priority = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    RequestedByRole = table.Column<int>(type: "int", nullable: false),
                    RequestedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RequestedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AssignedCounselorStaffId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    AssignedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    AssignedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReturnReasonFa = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ReviewNoteFa = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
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
                    table.PrimaryKey("PK_CounselingReferrals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CounselingReferrals_StaffMembers_AssignedCounselorStaffId",
                        column: x => x.AssignedCounselorStaffId,
                        principalTable: "StaffMembers",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_CounselingReferrals_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CounselingCases",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AcademicYearId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseNumber = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    ReferralId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CounselorStaffId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TitleFa = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Category = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    SupportGoalsFa = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    SharedSummaryFa = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    OpenedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    OpenedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ClosedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ClosedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ClosureReasonFa = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    FinalOutcomeFa = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    ReopenedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReopenedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReopenReasonFa = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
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
                    table.PrimaryKey("PK_CounselingCases", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CounselingCases_CounselingReferrals_ReferralId",
                        column: x => x.ReferralId,
                        principalTable: "CounselingReferrals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CounselingCases_StaffMembers_CounselorStaffId",
                        column: x => x.CounselorStaffId,
                        principalTable: "StaffMembers",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_CounselingCases_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CounselingRecommendations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TextFa = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    Audience = table.Column<int>(type: "int", nullable: false),
                    TargetGuardianId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TargetStaffId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PublishedByStaffId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PublishedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    IsRevoked = table.Column<bool>(type: "bit", nullable: false),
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
                    table.PrimaryKey("PK_CounselingRecommendations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CounselingRecommendations_CounselingCases_CaseId",
                        column: x => x.CaseId,
                        principalTable: "CounselingCases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CounselingRecommendations_StaffMembers_PublishedByStaffId",
                        column: x => x.PublishedByStaffId,
                        principalTable: "StaffMembers",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "CounselingSessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CounselorStaffId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ScheduledStartUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ScheduledEndUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Mode = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ActualStartUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ActualEndUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CounselorAttended = table.Column<bool>(type: "bit", nullable: false),
                    ParentAttended = table.Column<bool>(type: "bit", nullable: false),
                    StudentAttended = table.Column<bool>(type: "bit", nullable: false),
                    SessionSummaryFa = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    PrivateNoteFa = table.Column<string>(type: "nvarchar(max)", maxLength: 8000, nullable: true),
                    PublicRecommendationFa = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    CancelReasonFa = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    NextSessionAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    NextSessionNoteFa = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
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
                    table.PrimaryKey("PK_CounselingSessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CounselingSessions_CounselingCases_CaseId",
                        column: x => x.CaseId,
                        principalTable: "CounselingCases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CounselingSessions_StaffMembers_CounselorStaffId",
                        column: x => x.CounselorStaffId,
                        principalTable: "StaffMembers",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_CounselingCases_CounselorStaffId",
                table: "CounselingCases",
                column: "CounselorStaffId");

            migrationBuilder.CreateIndex(
                name: "IX_CounselingCases_ReferralId",
                table: "CounselingCases",
                column: "ReferralId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CounselingCases_SchoolId_CaseNumber",
                table: "CounselingCases",
                columns: new[] { "SchoolId", "CaseNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CounselingCases_SchoolId_CounselorStaffId_Status",
                table: "CounselingCases",
                columns: new[] { "SchoolId", "CounselorStaffId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_CounselingCases_SchoolId_StudentId_Status",
                table: "CounselingCases",
                columns: new[] { "SchoolId", "StudentId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_CounselingCases_StudentId",
                table: "CounselingCases",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_CounselingRecommendations_CaseId",
                table: "CounselingRecommendations",
                column: "CaseId");

            migrationBuilder.CreateIndex(
                name: "IX_CounselingRecommendations_PublishedByStaffId",
                table: "CounselingRecommendations",
                column: "PublishedByStaffId");

            migrationBuilder.CreateIndex(
                name: "IX_CounselingRecommendations_SchoolId_CaseId_Audience_IsRevoked",
                table: "CounselingRecommendations",
                columns: new[] { "SchoolId", "CaseId", "Audience", "IsRevoked" });

            migrationBuilder.CreateIndex(
                name: "IX_CounselingReferrals_AssignedCounselorStaffId",
                table: "CounselingReferrals",
                column: "AssignedCounselorStaffId");

            migrationBuilder.CreateIndex(
                name: "IX_CounselingReferrals_SchoolId_AssignedCounselorStaffId_Status",
                table: "CounselingReferrals",
                columns: new[] { "SchoolId", "AssignedCounselorStaffId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_CounselingReferrals_SchoolId_ReferenceNumber",
                table: "CounselingReferrals",
                columns: new[] { "SchoolId", "ReferenceNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CounselingReferrals_SchoolId_StudentId_Status",
                table: "CounselingReferrals",
                columns: new[] { "SchoolId", "StudentId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_CounselingReferrals_StudentId",
                table: "CounselingReferrals",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_CounselingSessions_CaseId",
                table: "CounselingSessions",
                column: "CaseId");

            migrationBuilder.CreateIndex(
                name: "IX_CounselingSessions_CounselorStaffId",
                table: "CounselingSessions",
                column: "CounselorStaffId");

            migrationBuilder.CreateIndex(
                name: "IX_CounselingSessions_SchoolId_CaseId",
                table: "CounselingSessions",
                columns: new[] { "SchoolId", "CaseId" });

            migrationBuilder.CreateIndex(
                name: "IX_CounselingSessions_SchoolId_CounselorStaffId_Status_ScheduledStartUtc",
                table: "CounselingSessions",
                columns: new[] { "SchoolId", "CounselorStaffId", "Status", "ScheduledStartUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CounselingRecommendations");

            migrationBuilder.DropTable(
                name: "CounselingSessions");

            migrationBuilder.DropTable(
                name: "CounselingCases");

            migrationBuilder.DropTable(
                name: "CounselingReferrals");
        }
    }
}
