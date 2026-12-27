using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Messenger.Server.Migrations
{
    /// <inheritdoc />
    public partial class RenameTextToBody : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "Text",
                table: "Messages",
                newName: "Body");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "Body",
                table: "Messages",
                newName: "Text");
        }
    }
}
