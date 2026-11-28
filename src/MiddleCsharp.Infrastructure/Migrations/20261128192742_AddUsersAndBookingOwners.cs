using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiddleCsharp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddUsersAndBookingOwners : Migration
    {
        private const string LegacyUserId = "00000000-0000-0000-0000-000000000001";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "user_id",
                table: "bookings",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "users",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    login = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    password_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_users", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_users_login",
                table: "users",
                column: "login",
                unique: true);

            // Bookings created before this sprint have no owner. Give them a service user
            // with an unusable password hash instead of dropping the rows.
            migrationBuilder.Sql(
                $"""
                 INSERT INTO users (id, login, password_hash, role)
                 SELECT '{LegacyUserId}', 'legacy', 'LEGACY_USER_WITHOUT_PASSWORD', 'User'
                 WHERE EXISTS (SELECT 1 FROM bookings WHERE user_id IS NULL);
                 """);

            migrationBuilder.Sql(
                $"""
                 UPDATE bookings
                 SET user_id = '{LegacyUserId}'
                 WHERE user_id IS NULL;
                 """);

            migrationBuilder.AlterColumn<Guid>(
                name: "user_id",
                table: "bookings",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_bookings_user_id_status",
                table: "bookings",
                columns: new[] { "user_id", "status" });

            migrationBuilder.AddForeignKey(
                name: "FK_bookings_users_user_id",
                table: "bookings",
                column: "user_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_bookings_users_user_id",
                table: "bookings");

            migrationBuilder.DropIndex(
                name: "IX_bookings_user_id_status",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "user_id",
                table: "bookings");

            migrationBuilder.DropTable(
                name: "users");
        }
    }
}
