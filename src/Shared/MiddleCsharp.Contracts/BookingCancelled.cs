namespace MiddleCsharp.Contracts;

/// <summary>
/// Published by Bookings after a confirmed booking is cancelled and persisted.
/// The Events service consumes it and returns the reserved seats.
/// </summary>
public sealed record BookingCancelled(
    Guid BookingId,
    Guid EventId,
    Guid UserId,
    int Seats,
    DateTime CancelledAt);
