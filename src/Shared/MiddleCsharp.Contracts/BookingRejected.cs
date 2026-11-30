namespace MiddleCsharp.Contracts;

/// <summary>
/// Published by Events when a confirmed booking cannot be applied to the event:
/// the event does not exist or it has no available seats. Bookings consumes the
/// message and moves the booking to Rejected, so a confirmation never stays
/// confirmed without a seat behind it.
/// </summary>
public sealed record BookingRejected(
    Guid BookingId,
    Guid EventId,
    string Reason,
    DateTime RejectedAt);
