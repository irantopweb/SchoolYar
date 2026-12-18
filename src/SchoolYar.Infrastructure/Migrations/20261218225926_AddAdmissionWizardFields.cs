using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolYar.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddAdmissionWizardFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ApplicationType",
                table: "AdmissionRequests",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "HowHeardAboutSchool",
                table: "AdmissionRequests",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InternalNote",
                table: "AdmissionRequests",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PreviousSchoolName",
                table: "AdmissionRequests",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ApplicationType",
                table: "AdmissionRequests");

            migrationBuilder.DropColumn(
                name: "HowHeardAboutSchool",
                table: "AdmissionRequests");

            migrationBuilder.DropColumn(
                name: "InternalNote",
                table: "AdmissionRequests");

            migrationBuilder.DropColumn(
                name: "PreviousSchoolName",
                table: "AdmissionRequests");
        }
    }
}
