using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolYar.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCounselingActions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CounselingActions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TitleFa = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    DescriptionFa = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    OwnerKind = table.Column<int>(type: "int", nullable: false),
                    OwnerStaffId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OwnerGuardianId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OwnerStudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DueAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ProgressNoteFa = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    ResultFa = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    DoneAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedByStaffId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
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
                    table.PrimaryKey("PK_CounselingActions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CounselingActions_CounselingCases_CaseId",
                        column: x => x.CaseId,
                        principalTable: "CounselingCases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CounselingActions_CaseId",
                table: "CounselingActions",
                column: "CaseId");

            migrationBuilder.CreateIndex(
                name: "IX_CounselingActions_SchoolId_CaseId_Status",
                table: "CounselingActions",
                columns: new[] { "SchoolId", "CaseId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_CounselingActions_SchoolId_Status_DueAtUtc",
                table: "CounselingActions",
                columns: new[] { "SchoolId", "Status", "DueAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CounselingActions");
        }
    }
}
