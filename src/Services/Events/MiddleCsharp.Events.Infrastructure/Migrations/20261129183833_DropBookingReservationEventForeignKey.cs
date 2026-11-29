using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiddleCsharp.Events.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class DropBookingReservationEventForeignKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_booking_reservations_events_event_id",
                table: "booking_reservations");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddForeignKey(
                name: "FK_booking_reservations_events_event_id",
                table: "booking_reservations",
                column: "event_id",
                principalTable: "events",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
