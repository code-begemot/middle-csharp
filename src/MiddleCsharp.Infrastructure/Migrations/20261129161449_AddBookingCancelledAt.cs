using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiddleCsharp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddBookingCancelledAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "cancelled_at",
                table: "bookings",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "cancelled_at",
                table: "bookings");
        }
    }
}
