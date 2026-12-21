using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolYar.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSubjectCoefficient : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "Coefficient",
                table: "Subjects",
                type: "decimal(6,2)",
                precision: 6,
                scale: 2,
                nullable: false,
                defaultValue: 1m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Coefficient",
                table: "Subjects");
        }
    }
}
