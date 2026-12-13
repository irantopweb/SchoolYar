using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolYar.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FixMessageDedupeIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Messages_DedupeKey",
                table: "Messages");

            migrationBuilder.CreateIndex(
                name: "IX_Messages_RecipientUserId_DedupeKey",
                table: "Messages",
                columns: new[] { "RecipientUserId", "DedupeKey" },
                unique: true,
                filter: "[DedupeKey] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Messages_RecipientUserId_DedupeKey",
                table: "Messages");

            migrationBuilder.CreateIndex(
                name: "IX_Messages_DedupeKey",
                table: "Messages",
                column: "DedupeKey",
                unique: true,
                filter: "[DedupeKey] IS NOT NULL");
        }
    }
}
