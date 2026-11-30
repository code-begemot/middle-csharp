namespace MiddleCsharp.Bookings.Domain.Exceptions;

/// <summary>
/// A request reached the service with semantically invalid input, such as an empty
/// event or user id. The presentation layer maps it to 400 Bad Request.
/// </summary>
public sealed class BookingValidationException : Exception
{
    public BookingValidationException(string message)
        : base(message)
    {
    }
}
