namespace MiddleCsharp.Bookings.Domain.Exceptions;

public sealed class BookingAccessDeniedException : Exception
{
    public BookingAccessDeniedException(Guid bookingId)
        : base($"You do not have access to booking '{bookingId}'.")
    {
        BookingId = bookingId;
    }

    public Guid BookingId { get; }
}
