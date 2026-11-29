using MiddleCsharp.Bookings.Domain.Enums;
using MiddleCsharp.Bookings.Domain.Exceptions;

namespace MiddleCsharp.Bookings.Domain.Entities;

public class Booking
{
    public const int SeatsPerBooking = 1;

    public Guid Id { get; private set; }
    public Guid EventId { get; private set; }
    public Guid UserId { get; private set; }
    public BookingStatus Status { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? ProcessedAt { get; private set; }
    public DateTime? CancelledAt { get; private set; }

    private Booking()
    {
    }

    public static Booking CreatePending(Guid eventId, Guid userId, DateTime createdAt)
    {
        if (eventId == Guid.Empty)
        {
            throw new ArgumentException("EventId is required.", nameof(eventId));
        }

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("UserId is required.", nameof(userId));
        }

        if (createdAt == default)
        {
            throw new ArgumentException("CreatedAt is required.", nameof(createdAt));
        }

        return new Booking
        {
            Id = Guid.NewGuid(),
            EventId = eventId,
            UserId = userId,
            Status = BookingStatus.Pending,
            CreatedAt = createdAt
        };
    }

    public void Confirm(DateTime processedAt) => Complete(BookingStatus.Confirmed, processedAt);

    public void Reject(DateTime processedAt) => Complete(BookingStatus.Rejected, processedAt);

    /// <summary>
    /// Rejects a booking that Events could not apply (unknown event or no seats left).
    /// Unlike <see cref="Reject"/>, it also accepts a confirmed booking, because the
    /// rejection arrives as a compensation message after the local confirmation.
    /// </summary>
    public void RejectAfterReservationFailure(DateTime rejectedAt)
    {
        if (Status != BookingStatus.Pending && Status != BookingStatus.Confirmed)
        {
            throw new InvalidOperationException(
                $"Booking {Id} cannot be rejected with status {Status}.");
        }

        if (rejectedAt == default)
        {
            throw new ArgumentException("RejectedAt is required.", nameof(rejectedAt));
        }

        Status = BookingStatus.Rejected;
        ProcessedAt = rejectedAt;
    }

    public void Cancel(DateTime cancelledAt)
    {
        if (Status == BookingStatus.Cancelled)
        {
            throw new BookingAlreadyCancelledException(Id);
        }

        if (Status != BookingStatus.Pending && Status != BookingStatus.Confirmed)
        {
            throw new BookingNotCancellableException(Id, Status);
        }

        if (cancelledAt == default)
        {
            throw new ArgumentException("CancelledAt is required.", nameof(cancelledAt));
        }

        Status = BookingStatus.Cancelled;
        CancelledAt = cancelledAt;
    }

    private void Complete(BookingStatus status, DateTime processedAt)
    {
        if (Status != BookingStatus.Pending)
        {
            throw new InvalidOperationException(
                $"Booking {Id} is already processed with status {Status}.");
        }

        if (processedAt == default)
        {
            throw new ArgumentException("ProcessedAt is required.", nameof(processedAt));
        }

        Status = status;
        ProcessedAt = processedAt;
    }
}
