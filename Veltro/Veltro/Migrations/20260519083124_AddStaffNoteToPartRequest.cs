using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Veltro.Migrations
{
    /// <inheritdoc />
    public partial class AddStaffNoteToPartRequest : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "StaffNote",
                table: "PartRequests",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "StaffNote",
                table: "PartRequests");
        }
    }
}
