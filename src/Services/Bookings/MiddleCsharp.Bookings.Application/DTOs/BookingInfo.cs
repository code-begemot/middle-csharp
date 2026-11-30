using MiddleCsharp.Bookings.Domain.Enums;

namespace MiddleCsharp.Bookings.Application.DTOs;

public class BookingInfo
{
    public Guid Id { get; init; }
    public Guid EventId { get; init; }
    public Guid UserId { get; init; }
    public BookingStatus Status { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? ProcessedAt { get; init; }
    public DateTime? CancelledAt { get; init; }
}
