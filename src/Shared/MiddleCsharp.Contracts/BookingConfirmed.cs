namespace MiddleCsharp.Contracts;

/// <summary>
/// Published by Bookings after a pending booking is confirmed and persisted.
/// The Events service consumes it and decrements the available seats.
/// </summary>
public sealed record BookingConfirmed(
    Guid BookingId,
    Guid EventId,
    Guid UserId,
    int Seats,
    DateTime ConfirmedAt);
