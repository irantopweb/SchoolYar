using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolYar.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddHomeworkGradingDelegation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "HomeworkGradingDelegations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HomeworkId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DelegateStaffId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DelegatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReasonFa = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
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
                    table.PrimaryKey("PK_HomeworkGradingDelegations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HomeworkGradingDelegations_Homeworks_HomeworkId",
                        column: x => x.HomeworkId,
                        principalTable: "Homeworks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_HomeworkGradingDelegations_StaffMembers_DelegateStaffId",
                        column: x => x.DelegateStaffId,
                        principalTable: "StaffMembers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_HomeworkGradingDelegations_DelegateStaffId",
                table: "HomeworkGradingDelegations",
                column: "DelegateStaffId");

            migrationBuilder.CreateIndex(
                name: "IX_HomeworkGradingDelegations_HomeworkId",
                table: "HomeworkGradingDelegations",
                column: "HomeworkId");

            migrationBuilder.CreateIndex(
                name: "IX_HomeworkGradingDelegations_SchoolId_HomeworkId_DelegateStaffId_IsActive",
                table: "HomeworkGradingDelegations",
                columns: new[] { "SchoolId", "HomeworkId", "DelegateStaffId", "IsActive" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "HomeworkGradingDelegations");
        }
    }
}
