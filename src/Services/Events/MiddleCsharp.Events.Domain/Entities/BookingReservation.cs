using MiddleCsharp.Events.Domain.Enums;

namespace MiddleCsharp.Events.Domain.Entities;

/// <summary>
/// Projection of a booking as seen by this service. The booking id is the primary key,
/// so a redelivered Kafka message cannot take seats twice, and a cancellation releases
/// seats only when they were actually reserved.
/// </summary>
public sealed class BookingReservation
{
    public Guid BookingId { get; private set; }
    public Guid EventId { get; private set; }
    public int Seats { get; private set; }
    public BookingReservationStatus Status { get; private set; }
    public DateTime ProcessedAt { get; private set; }
    public DateTime? ReleasedAt { get; private set; }

    private BookingReservation()
    {
    }

    public static BookingReservation CreateReserved(
        Guid bookingId,
        Guid eventId,
        int seats,
        DateTime processedAt) =>
        Create(bookingId, eventId, seats, BookingReservationStatus.Reserved, processedAt);

    /// <summary>
    /// Records a booking that could not be applied. The seat count is informational and
    /// may be non-positive when the producer sent an invalid value. The row makes a
    /// redelivery apply nothing and republish the rejection safely.
    /// </summary>
    public static BookingReservation CreateRejected(
        Guid bookingId,
        Guid eventId,
        int seats,
        DateTime processedAt) =>
        Create(bookingId, eventId, seats, BookingReservationStatus.Rejected, processedAt);

    /// <summary>
    /// Records a cancellation that arrived before the matching BookingConfirmed.
    /// Kafka does not order messages across topics, so the confirmation may still be
    /// delivered later; the existing row makes the handler ignore it.
    /// </summary>
    public static BookingReservation CreateCancelled(
        Guid bookingId,
        Guid eventId,
        int seats,
        DateTime processedAt) =>
        Create(bookingId, eventId, seats, BookingReservationStatus.Cancelled, processedAt);

    public void Release(DateTime releasedAt)
    {
        if (Status != BookingReservationStatus.Reserved)
        {
            throw new InvalidOperationException(
                $"Booking {BookingId} is not reserved and cannot be released (status {Status}).");
        }

        if (releasedAt == default)
        {
            throw new ArgumentException("ReleasedAt is required.", nameof(releasedAt));
        }

        Status = BookingReservationStatus.Released;
        ReleasedAt = releasedAt;
    }

    private static BookingReservation Create(
        Guid bookingId,
        Guid eventId,
        int seats,
        BookingReservationStatus status,
        DateTime processedAt)
    {
        if (bookingId == Guid.Empty)
        {
            throw new ArgumentException("BookingId is required.", nameof(bookingId));
        }

        if (eventId == Guid.Empty)
        {
            throw new ArgumentException("EventId is required.", nameof(eventId));
        }

        if (seats <= 0 && status != BookingReservationStatus.Rejected)
        {
            throw new ArgumentOutOfRangeException(nameof(seats), seats, "Seats must be greater than zero.");
        }

        if (processedAt == default)
        {
            throw new ArgumentException("ProcessedAt is required.", nameof(processedAt));
        }

        return new BookingReservation
        {
            BookingId = bookingId,
            EventId = eventId,
            Seats = seats,
            Status = status,
            ProcessedAt = processedAt
        };
    }
}
