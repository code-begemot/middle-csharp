using MiddleCsharp.Bookings.Domain.Enums;

namespace MiddleCsharp.Bookings.Domain.Exceptions;

public sealed class BookingNotCancellableException : Exception
{
    public BookingNotCancellableException(Guid bookingId, BookingStatus status)
        : base($"Booking '{bookingId}' cannot be cancelled because it has status '{status}'.")
    {
        BookingId = bookingId;
        Status = status;
    }

    public Guid BookingId { get; }

    public BookingStatus Status { get; }
}
