using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MiddleCsharp.Events.Domain.Entities;

namespace MiddleCsharp.Events.Infrastructure.Persistence.Configurations;

internal sealed class BookingReservationConfiguration : IEntityTypeConfiguration<BookingReservation>
{
    public void Configure(EntityTypeBuilder<BookingReservation> builder)
    {
        builder.ToTable("booking_reservations");

        builder.HasKey(reservation => reservation.BookingId);
        builder.Property(reservation => reservation.BookingId)
            .HasColumnName("booking_id")
            .ValueGeneratedNever();

        builder.Property(reservation => reservation.EventId)
            .HasColumnName("event_id")
            .IsRequired();

        builder.Property(reservation => reservation.Seats)
            .HasColumnName("seats")
            .IsRequired();

        builder.Property(reservation => reservation.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(reservation => reservation.ProcessedAt)
            .HasColumnName("processed_at")
            .HasColumnType("timestamp with time zone")
            .IsRequired();

        builder.Property(reservation => reservation.ReleasedAt)
            .HasColumnName("released_at")
            .HasColumnType("timestamp with time zone");

        builder.HasIndex(reservation => reservation.EventId);

        builder.HasOne<Event>()
            .WithMany()
            .HasForeignKey(reservation => reservation.EventId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
