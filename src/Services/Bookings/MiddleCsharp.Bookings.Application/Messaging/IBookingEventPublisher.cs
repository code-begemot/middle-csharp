namespace MiddleCsharp.Bookings.Application.Messaging;

/// <summary>
/// Port for publishing a serialized integration event. The transactional outbox stores
/// topic, key and payload, and the background publisher hands them to this port.
/// </summary>
public interface IBookingEventPublisher
{
    Task PublishAsync(
        string topic,
        string key,
        string payload,
        CancellationToken cancellationToken = default);
}
