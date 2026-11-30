using MiddleCsharp.Contracts;

namespace MiddleCsharp.Events.Application.Messaging;

/// <summary>
/// Port for telling Bookings that a confirmed booking could not be applied to the
/// event. The Kafka implementation lives in Infrastructure.
/// </summary>
public interface IBookingRejectedPublisher
{
    Task PublishRejectedAsync(
        BookingRejected message,
        CancellationToken cancellationToken = default);
}
