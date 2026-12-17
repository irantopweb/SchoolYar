using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolYar.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPhase2EmergencyRescheduling : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "RequiredSpaceType",
                table: "Subjects",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PhysicalSpaces",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Type = table.Column<int>(type: "int", nullable: false),
                    Capacity = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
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
                    table.PrimaryKey("PK_PhysicalSpaces", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RescheduleRuns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AcademicYearId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BasePlanId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TriggerEventIdsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ImpactSummaryJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ScenariosJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    SelectedScenarioFa = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ApprovedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ApprovedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    PublishedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ValidFrom = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ValidUntil = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FailureReasonFa = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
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
                    table.PrimaryKey("PK_RescheduleRuns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RescheduleRuns_AcademicYears_AcademicYearId",
                        column: x => x.AcademicYearId,
                        principalTable: "AcademicYears",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RescheduleRuns_TimetablePlans_BasePlanId",
                        column: x => x.BasePlanId,
                        principalTable: "TimetablePlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SchoolEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AcademicYearId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Type = table.Column<int>(type: "int", nullable: false),
                    StartAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EndAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReasonFa = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    ScopeJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ReportedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Priority = table.Column<int>(type: "int", nullable: false),
                    ResolvedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ResolvedByRunId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    NotesFa = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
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
                    table.PrimaryKey("PK_SchoolEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SchoolEvents_AcademicYears_AcademicYearId",
                        column: x => x.AcademicYearId,
                        principalTable: "AcademicYears",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SchoolTimetablePolicies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    NoIntermediateGaps = table.Column<bool>(type: "bit", nullable: false),
                    StartFromFirstPeriod = table.Column<bool>(type: "bit", nullable: false),
                    MaxPeriodsPerDay = table.Column<int>(type: "int", nullable: true),
                    MinPeriodsPerDay = table.Column<int>(type: "int", nullable: true),
                    BalancedDailyHours = table.Column<bool>(type: "bit", nullable: false),
                    NoSinglePeriodDays = table.Column<bool>(type: "bit", nullable: false),
                    BreakPeriodsCsv = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    SoftGapPenalty = table.Column<double>(type: "float", nullable: true),
                    DailyBalancePenalty = table.Column<double>(type: "float", nullable: true),
                    SinglePeriodDayPenalty = table.Column<double>(type: "float", nullable: true),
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
                    table.PrimaryKey("PK_SchoolTimetablePolicies", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RescheduleRunEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RunId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ScenarioFa = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ClassroomId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TeacherStaffId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DayOfWeek = table.Column<int>(type: "int", nullable: false),
                    PeriodIndex = table.Column<int>(type: "int", nullable: false),
                    ChangeType = table.Column<int>(type: "int", nullable: false),
                    IsUncovered = table.Column<bool>(type: "bit", nullable: false),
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
                    table.PrimaryKey("PK_RescheduleRunEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RescheduleRunEntries_Classrooms_ClassroomId",
                        column: x => x.ClassroomId,
                        principalTable: "Classrooms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RescheduleRunEntries_RescheduleRuns_RunId",
                        column: x => x.RunId,
                        principalTable: "RescheduleRuns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RescheduleRunEntries_StaffMembers_TeacherStaffId",
                        column: x => x.TeacherStaffId,
                        principalTable: "StaffMembers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_RescheduleRunEntries_Subjects_SubjectId",
                        column: x => x.SubjectId,
                        principalTable: "Subjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PhysicalSpaces_SchoolId_Type",
                table: "PhysicalSpaces",
                columns: new[] { "SchoolId", "Type" });

            migrationBuilder.CreateIndex(
                name: "IX_RescheduleRunEntries_ClassroomId",
                table: "RescheduleRunEntries",
                column: "ClassroomId");

            migrationBuilder.CreateIndex(
                name: "IX_RescheduleRunEntries_RunId_ScenarioFa",
                table: "RescheduleRunEntries",
                columns: new[] { "RunId", "ScenarioFa" });

            migrationBuilder.CreateIndex(
                name: "IX_RescheduleRunEntries_RunId_ScenarioFa_ClassroomId_DayOfWeek_PeriodIndex",
                table: "RescheduleRunEntries",
                columns: new[] { "RunId", "ScenarioFa", "ClassroomId", "DayOfWeek", "PeriodIndex" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RescheduleRunEntries_SchoolId_ClassroomId",
                table: "RescheduleRunEntries",
                columns: new[] { "SchoolId", "ClassroomId" });

            migrationBuilder.CreateIndex(
                name: "IX_RescheduleRunEntries_SubjectId",
                table: "RescheduleRunEntries",
                column: "SubjectId");

            migrationBuilder.CreateIndex(
                name: "IX_RescheduleRunEntries_TeacherStaffId",
                table: "RescheduleRunEntries",
                column: "TeacherStaffId");

            migrationBuilder.CreateIndex(
                name: "IX_RescheduleRuns_AcademicYearId",
                table: "RescheduleRuns",
                column: "AcademicYearId");

            migrationBuilder.CreateIndex(
                name: "IX_RescheduleRuns_BasePlanId",
                table: "RescheduleRuns",
                column: "BasePlanId");

            migrationBuilder.CreateIndex(
                name: "IX_RescheduleRuns_SchoolId_Status",
                table: "RescheduleRuns",
                columns: new[] { "SchoolId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_RescheduleRuns_SchoolId_ValidUntil",
                table: "RescheduleRuns",
                columns: new[] { "SchoolId", "ValidUntil" });

            migrationBuilder.CreateIndex(
                name: "IX_SchoolEvents_AcademicYearId",
                table: "SchoolEvents",
                column: "AcademicYearId");

            migrationBuilder.CreateIndex(
                name: "IX_SchoolEvents_SchoolId_StartAt",
                table: "SchoolEvents",
                columns: new[] { "SchoolId", "StartAt" });

            migrationBuilder.CreateIndex(
                name: "IX_SchoolEvents_SchoolId_Status",
                table: "SchoolEvents",
                columns: new[] { "SchoolId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_SchoolTimetablePolicies_SchoolId",
                table: "SchoolTimetablePolicies",
                column: "SchoolId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PhysicalSpaces");

            migrationBuilder.DropTable(
                name: "RescheduleRunEntries");

            migrationBuilder.DropTable(
                name: "SchoolEvents");

            migrationBuilder.DropTable(
                name: "SchoolTimetablePolicies");

            migrationBuilder.DropTable(
                name: "RescheduleRuns");

            migrationBuilder.DropColumn(
                name: "RequiredSpaceType",
                table: "Subjects");
        }
    }
}
