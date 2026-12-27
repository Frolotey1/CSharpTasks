using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Messenger.Server.Migrations
{
    /// <inheritdoc />
    public partial class FixSystemUserId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "Users",
                keyColumn: "Id",
                keyValue: 1000);

            migrationBuilder.InsertData(
                table: "Users",
                columns: new[] { "Id", "CreatedAt", "LastReadMessageId", "LastSeenAt", "PasswordHash", "PasswordSalt", "UserName" },
                values: new object[] { 1, new DateTime(2025, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), 0, new DateTime(2025, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "!", "!", "Test" });

            migrationBuilder.Sql("DELETE FROM sqlite_sequence WHERE name = 'Users';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "Users",
                keyColumn: "Id",
                keyValue: 1);

            migrationBuilder.InsertData(
                table: "Users",
                columns: new[] { "Id", "CreatedAt", "LastReadMessageId", "LastSeenAt", "PasswordHash", "PasswordSalt", "UserName" },
                values: new object[] { 1000, new DateTime(2025, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), 0, new DateTime(2025, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "!", "!", "Test" });
        }
    }
}
