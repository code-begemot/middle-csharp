namespace MiddleCsharp.Events.Domain.Enums;

/// <summary>
/// Outcome of applying a booking message to this service. The value is stored as
/// text so the table stays readable in PostgreSQL.
/// </summary>
public enum BookingReservationStatus
{
    Reserved,
    Rejected,
    Released,

    /// <summary>
    /// Tombstone for a cancellation that arrived before its BookingConfirmed. Late
    /// confirmations are ignored instead of reserving a seat nobody will release.
    /// </summary>
    Cancelled
}
