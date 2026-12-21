using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolYar.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddExamSubjectAndStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Status",
                table: "Exams",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "SubjectId",
                table: "Exams",
                type: "uniqueidentifier",
                nullable: true);

            // آزمون‌های موجود پیش از این مفهوم انتشار نداشتند و نمراتشان برای دانش‌آموز/والد قابل مشاهده بود؛
            // برای حفظ رفتار فعلی، همه منتشرشده (Published=2) می‌شوند. آزمون‌های جدید از پیش‌نویس (0) آغاز می‌شوند.
            migrationBuilder.Sql("UPDATE [Exams] SET [Status] = 2;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Status",
                table: "Exams");

            migrationBuilder.DropColumn(
                name: "SubjectId",
                table: "Exams");
        }
    }
}
