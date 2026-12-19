using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolYar.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddAdmissionAssessment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AdmissionAssessmentPolicies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AcademicYearId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GradeLevel = table.Column<int>(type: "int", nullable: true),
                    ApplicationType = table.Column<int>(type: "int", nullable: true),
                    TitleFa = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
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
                    table.PrimaryKey("PK_AdmissionAssessmentPolicies", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AdmissionAssessmentPolicies_AcademicYears_AcademicYearId",
                        column: x => x.AcademicYearId,
                        principalTable: "AcademicYears",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AdmissionDecisions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AdmissionRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DecisionType = table.Column<int>(type: "int", nullable: false),
                    ConditionsFa = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ReasonFa = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    NotesFa = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    DecidedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DecidedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AssessmentSnapshotFa = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    ConditionsMetAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ConditionsMetByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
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
                    table.PrimaryKey("PK_AdmissionDecisions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AdmissionDecisions_AdmissionRequests_AdmissionRequestId",
                        column: x => x.AdmissionRequestId,
                        principalTable: "AdmissionRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AdmissionAssessmentPolicyStages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PolicyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StageType = table.Column<int>(type: "int", nullable: false),
                    TitleFa = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    OrderNo = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    IsRequired = table.Column<bool>(type: "bit", nullable: false),
                    MaxScore = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Weight = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    MinPassScore = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    AllowsRetake = table.Column<bool>(type: "bit", nullable: false),
                    ResponsibleRoleFa = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    DescriptionFa = table.Column<string>(type: "nvarchar(600)", maxLength: 600, nullable: true),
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
                    table.PrimaryKey("PK_AdmissionAssessmentPolicyStages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AdmissionAssessmentPolicyStages_AdmissionAssessmentPolicies_PolicyId",
                        column: x => x.PolicyId,
                        principalTable: "AdmissionAssessmentPolicies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AdmissionAssessmentCriteria",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PolicyStageId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TitleFa = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    GuidanceFa = table.Column<string>(type: "nvarchar(600)", maxLength: 600, nullable: true),
                    MaxScore = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Weight = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    DescriptionFa = table.Column<string>(type: "nvarchar(600)", maxLength: 600, nullable: true),
                    IsRequired = table.Column<bool>(type: "bit", nullable: false),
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
                    table.PrimaryKey("PK_AdmissionAssessmentCriteria", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AdmissionAssessmentCriteria_AdmissionAssessmentPolicyStages_PolicyStageId",
                        column: x => x.PolicyStageId,
                        principalTable: "AdmissionAssessmentPolicyStages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AdmissionEntranceExams",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AcademicYearId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PolicyStageId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TitleFa = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    TargetGradeLevel = table.Column<int>(type: "int", nullable: true),
                    ExamAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DurationMinutes = table.Column<int>(type: "int", nullable: false),
                    LocationFa = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    SeatCapacity = table.Column<int>(type: "int", nullable: true),
                    ResponsibleUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    DescriptionFa = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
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
                    table.PrimaryKey("PK_AdmissionEntranceExams", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AdmissionEntranceExams_AcademicYears_AcademicYearId",
                        column: x => x.AcademicYearId,
                        principalTable: "AcademicYears",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AdmissionEntranceExams_AdmissionAssessmentPolicyStages_PolicyStageId",
                        column: x => x.PolicyStageId,
                        principalTable: "AdmissionAssessmentPolicyStages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "AdmissionInterviewSessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AdmissionRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PolicyStageId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    InterviewType = table.Column<int>(type: "int", nullable: false),
                    Mode = table.Column<int>(type: "int", nullable: false),
                    ScheduledAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DurationMinutes = table.Column<int>(type: "int", nullable: false),
                    LocationFa = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    OnlineMeetingLink = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    InterviewerUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    CancellationReasonFa = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    NotesFa = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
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
                    table.PrimaryKey("PK_AdmissionInterviewSessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AdmissionInterviewSessions_AdmissionAssessmentPolicyStages_PolicyStageId",
                        column: x => x.PolicyStageId,
                        principalTable: "AdmissionAssessmentPolicyStages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_AdmissionInterviewSessions_AdmissionRequests_AdmissionRequestId",
                        column: x => x.AdmissionRequestId,
                        principalTable: "AdmissionRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AdmissionStageExemptions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AdmissionRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PolicyStageId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReasonFa = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ExemptedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ExemptedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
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
                    table.PrimaryKey("PK_AdmissionStageExemptions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AdmissionStageExemptions_AdmissionAssessmentPolicyStages_PolicyStageId",
                        column: x => x.PolicyStageId,
                        principalTable: "AdmissionAssessmentPolicyStages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AdmissionStageExemptions_AdmissionRequests_AdmissionRequestId",
                        column: x => x.AdmissionRequestId,
                        principalTable: "AdmissionRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AdmissionStageResults",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AdmissionRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PolicyStageId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Score = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    Outcome = table.Column<int>(type: "int", nullable: false),
                    SourceFa = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    NoteFa = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RecordedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RecordedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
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
                    table.PrimaryKey("PK_AdmissionStageResults", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AdmissionStageResults_AdmissionAssessmentPolicyStages_PolicyStageId",
                        column: x => x.PolicyStageId,
                        principalTable: "AdmissionAssessmentPolicyStages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AdmissionStageResults_AdmissionRequests_AdmissionRequestId",
                        column: x => x.AdmissionRequestId,
                        principalTable: "AdmissionRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AdmissionExamRegistrations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ExamId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AdmissionRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AttendanceStatus = table.Column<int>(type: "int", nullable: false),
                    NotesFa = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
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
                    table.PrimaryKey("PK_AdmissionExamRegistrations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AdmissionExamRegistrations_AdmissionEntranceExams_ExamId",
                        column: x => x.ExamId,
                        principalTable: "AdmissionEntranceExams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AdmissionExamRegistrations_AdmissionRequests_AdmissionRequestId",
                        column: x => x.AdmissionRequestId,
                        principalTable: "AdmissionRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AdmissionExamSubjects",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ExamId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TitleFa = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    MaxScore = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    MinPassScore = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    Coefficient = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Weight = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    IsRequired = table.Column<bool>(type: "bit", nullable: false),
                    OrderNo = table.Column<int>(type: "int", nullable: false),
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
                    table.PrimaryKey("PK_AdmissionExamSubjects", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AdmissionExamSubjects_AdmissionEntranceExams_ExamId",
                        column: x => x.ExamId,
                        principalTable: "AdmissionEntranceExams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AdmissionInterviewEvaluations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AdmissionRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PolicyStageId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    EvaluatorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    StrengthsFa = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    EducationalNeedsFa = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ExpertNotesFa = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Recommendation = table.Column<int>(type: "int", nullable: false),
                    FinalizedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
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
                    table.PrimaryKey("PK_AdmissionInterviewEvaluations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AdmissionInterviewEvaluations_AdmissionAssessmentPolicyStages_PolicyStageId",
                        column: x => x.PolicyStageId,
                        principalTable: "AdmissionAssessmentPolicyStages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_AdmissionInterviewEvaluations_AdmissionInterviewSessions_SessionId",
                        column: x => x.SessionId,
                        principalTable: "AdmissionInterviewSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_AdmissionInterviewEvaluations_AdmissionRequests_AdmissionRequestId",
                        column: x => x.AdmissionRequestId,
                        principalTable: "AdmissionRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AdmissionExamScores",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RegistrationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Score = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    CommentFa = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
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
                    table.PrimaryKey("PK_AdmissionExamScores", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AdmissionExamScores_AdmissionExamRegistrations_RegistrationId",
                        column: x => x.RegistrationId,
                        principalTable: "AdmissionExamRegistrations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AdmissionExamScores_AdmissionExamSubjects_SubjectId",
                        column: x => x.SubjectId,
                        principalTable: "AdmissionExamSubjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AdmissionEvaluationScores",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EvaluationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CriterionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Score = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    CommentFa = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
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
                    table.PrimaryKey("PK_AdmissionEvaluationScores", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AdmissionEvaluationScores_AdmissionAssessmentCriteria_CriterionId",
                        column: x => x.CriterionId,
                        principalTable: "AdmissionAssessmentCriteria",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AdmissionEvaluationScores_AdmissionInterviewEvaluations_EvaluationId",
                        column: x => x.EvaluationId,
                        principalTable: "AdmissionInterviewEvaluations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionAssessmentCriteria_PolicyStageId",
                table: "AdmissionAssessmentCriteria",
                column: "PolicyStageId");

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionAssessmentPolicies_AcademicYearId",
                table: "AdmissionAssessmentPolicies",
                column: "AcademicYearId");

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionAssessmentPolicies_SchoolId_AcademicYearId_IsActive",
                table: "AdmissionAssessmentPolicies",
                columns: new[] { "SchoolId", "AcademicYearId", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionAssessmentPolicyStages_PolicyId_OrderNo",
                table: "AdmissionAssessmentPolicyStages",
                columns: new[] { "PolicyId", "OrderNo" });

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionAssessmentPolicyStages_SchoolId_StageType",
                table: "AdmissionAssessmentPolicyStages",
                columns: new[] { "SchoolId", "StageType" });

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionDecisions_AdmissionRequestId",
                table: "AdmissionDecisions",
                column: "AdmissionRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionEntranceExams_AcademicYearId",
                table: "AdmissionEntranceExams",
                column: "AcademicYearId");

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionEntranceExams_ExamAtUtc",
                table: "AdmissionEntranceExams",
                column: "ExamAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionEntranceExams_PolicyStageId",
                table: "AdmissionEntranceExams",
                column: "PolicyStageId");

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionEntranceExams_SchoolId_AcademicYearId_Status",
                table: "AdmissionEntranceExams",
                columns: new[] { "SchoolId", "AcademicYearId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionEvaluationScores_CriterionId",
                table: "AdmissionEvaluationScores",
                column: "CriterionId");

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionEvaluationScores_EvaluationId_CriterionId",
                table: "AdmissionEvaluationScores",
                columns: new[] { "EvaluationId", "CriterionId" },
                unique: true,
                filter: "IsDeleted = 0");

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionExamRegistrations_AdmissionRequestId",
                table: "AdmissionExamRegistrations",
                column: "AdmissionRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionExamRegistrations_ExamId_AdmissionRequestId",
                table: "AdmissionExamRegistrations",
                columns: new[] { "ExamId", "AdmissionRequestId" },
                unique: true,
                filter: "IsDeleted = 0");

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionExamScores_RegistrationId_SubjectId",
                table: "AdmissionExamScores",
                columns: new[] { "RegistrationId", "SubjectId" },
                unique: true,
                filter: "IsDeleted = 0");

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionExamScores_SubjectId",
                table: "AdmissionExamScores",
                column: "SubjectId");

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionExamSubjects_ExamId_OrderNo",
                table: "AdmissionExamSubjects",
                columns: new[] { "ExamId", "OrderNo" });

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionInterviewEvaluations_AdmissionRequestId_PolicyStageId_Status",
                table: "AdmissionInterviewEvaluations",
                columns: new[] { "AdmissionRequestId", "PolicyStageId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionInterviewEvaluations_PolicyStageId",
                table: "AdmissionInterviewEvaluations",
                column: "PolicyStageId");

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionInterviewEvaluations_SessionId",
                table: "AdmissionInterviewEvaluations",
                column: "SessionId");

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionInterviewSessions_AdmissionRequestId",
                table: "AdmissionInterviewSessions",
                column: "AdmissionRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionInterviewSessions_InterviewerUserId_ScheduledAtUtc",
                table: "AdmissionInterviewSessions",
                columns: new[] { "InterviewerUserId", "ScheduledAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionInterviewSessions_PolicyStageId",
                table: "AdmissionInterviewSessions",
                column: "PolicyStageId");

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionInterviewSessions_SchoolId_AdmissionRequestId_Status",
                table: "AdmissionInterviewSessions",
                columns: new[] { "SchoolId", "AdmissionRequestId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionStageExemptions_AdmissionRequestId_PolicyStageId",
                table: "AdmissionStageExemptions",
                columns: new[] { "AdmissionRequestId", "PolicyStageId" },
                unique: true,
                filter: "IsDeleted = 0");

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionStageExemptions_PolicyStageId",
                table: "AdmissionStageExemptions",
                column: "PolicyStageId");

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionStageResults_AdmissionRequestId_PolicyStageId",
                table: "AdmissionStageResults",
                columns: new[] { "AdmissionRequestId", "PolicyStageId" });

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionStageResults_PolicyStageId",
                table: "AdmissionStageResults",
                column: "PolicyStageId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AdmissionDecisions");

            migrationBuilder.DropTable(
                name: "AdmissionEvaluationScores");

            migrationBuilder.DropTable(
                name: "AdmissionExamScores");

            migrationBuilder.DropTable(
                name: "AdmissionStageExemptions");

            migrationBuilder.DropTable(
                name: "AdmissionStageResults");

            migrationBuilder.DropTable(
                name: "AdmissionAssessmentCriteria");

            migrationBuilder.DropTable(
                name: "AdmissionInterviewEvaluations");

            migrationBuilder.DropTable(
                name: "AdmissionExamRegistrations");

            migrationBuilder.DropTable(
                name: "AdmissionExamSubjects");

            migrationBuilder.DropTable(
                name: "AdmissionInterviewSessions");

            migrationBuilder.DropTable(
                name: "AdmissionEntranceExams");

            migrationBuilder.DropTable(
                name: "AdmissionAssessmentPolicyStages");

            migrationBuilder.DropTable(
                name: "AdmissionAssessmentPolicies");
        }
    }
}
