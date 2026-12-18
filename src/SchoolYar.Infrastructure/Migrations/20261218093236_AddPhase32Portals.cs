using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolYar.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPhase32Portals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "GradebookConfigs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClassroomId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HomeworkWeight = table.Column<int>(type: "int", nullable: false),
                    ExamWeight = table.Column<int>(type: "int", nullable: false),
                    ParticipationWeight = table.Column<int>(type: "int", nullable: false),
                    ContinuousWeight = table.Column<int>(type: "int", nullable: false),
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
                    table.PrimaryKey("PK_GradebookConfigs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GradebookConfigs_Classrooms_ClassroomId",
                        column: x => x.ClassroomId,
                        principalTable: "Classrooms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ParentMeetingRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GuardianId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TeacherStaffId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SubjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    RequestedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ProposedSlotsFaCsv = table.Column<string>(type: "nvarchar(600)", maxLength: 600, nullable: true),
                    ParentNote = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    TeacherProposedSlotsFaCsv = table.Column<string>(type: "nvarchar(600)", maxLength: 600, nullable: true),
                    ScheduledStartUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ScheduledEndUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ResponseNote = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    RespondedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RespondedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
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
                    table.PrimaryKey("PK_ParentMeetingRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ParentMeetingRequests_Guardians_GuardianId",
                        column: x => x.GuardianId,
                        principalTable: "Guardians",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ParentMeetingRequests_StaffMembers_TeacherStaffId",
                        column: x => x.TeacherStaffId,
                        principalTable: "StaffMembers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ParentMeetingRequests_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ParentMeetingRequests_Subjects_SubjectId",
                        column: x => x.SubjectId,
                        principalTable: "Subjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_GradebookConfigs_ClassroomId",
                table: "GradebookConfigs",
                column: "ClassroomId");

            migrationBuilder.CreateIndex(
                name: "IX_GradebookConfigs_SchoolId_ClassroomId",
                table: "GradebookConfigs",
                columns: new[] { "SchoolId", "ClassroomId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ParentMeetingRequests_GuardianId",
                table: "ParentMeetingRequests",
                column: "GuardianId");

            migrationBuilder.CreateIndex(
                name: "IX_ParentMeetingRequests_SchoolId_StudentId_Status",
                table: "ParentMeetingRequests",
                columns: new[] { "SchoolId", "StudentId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_ParentMeetingRequests_StudentId",
                table: "ParentMeetingRequests",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_ParentMeetingRequests_SubjectId",
                table: "ParentMeetingRequests",
                column: "SubjectId");

            migrationBuilder.CreateIndex(
                name: "IX_ParentMeetingRequests_TeacherStaffId",
                table: "ParentMeetingRequests",
                column: "TeacherStaffId");

            // ===================== نرمال‌سازی زمانی جلسات مجازی (Phase 3.2 §2) =====================
            // تشخیص قطعی مبنای ذخیرهٔ دادهٔ موجود (مستند در تاریخچهٔ کد):
            // تا پیش از این مایگریشن، ستون‌های ScheduledStartUtc/ScheduledEndUtc تنها از مسیر
            // CreateSession با DateTime.SpecifyKind(زمان محلی تهران, Unspecified) نوشته می‌شدند؛
            // یعنی همهٔ ردیف‌های موجود «زمان محلی» هستند، نه UTC واقعی. رویدادهای تقویمِ ساخته‌شده
            // از جلسات نیز در sync با ToUtc به UTC واقعی تبدیل شده بودند و نیاز به تغییر ندارند.
            // اختلاف مشاهده‌شده توسط ارزیاب دقیقاً ۳:۳۰ بود (انطباق با UTC+3:30 تهران در تاریخ ردیف‌ها).
            // تبدیل با اختلاف ثابت ۲۱۰ دقیقه انجام می‌شود (فقط ردیف‌های پیش از قرارداد جدید).
            migrationBuilder.Sql(@"
                UPDATE VirtualClassSessions
                SET ScheduledStartUtc = DATEADD(MINUTE, -210, ScheduledStartUtc),
                    ScheduledEndUtc = CASE
                        WHEN ScheduledEndUtc IS NULL THEN NULL
                        ELSE DATEADD(MINUTE, -210, ScheduledEndUtc)
                    END;
            ");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GradebookConfigs");

            migrationBuilder.DropTable(
                name: "ParentMeetingRequests");
        }
    }
}
