using MiddleCsharp.Domain.Entities;

namespace MiddleCsharp.Application.DTOs;

public static class BookingMappingExtensions
{
    public static BookingInfo ToInfo(this Booking booking) => new()
    {
        Id = booking.Id,
        EventId = booking.EventId,
        UserId = booking.UserId,
        Status = booking.Status,
        CreatedAt = booking.CreatedAt,
        ProcessedAt = booking.ProcessedAt,
        CancelledAt = booking.CancelledAt
    };
}
