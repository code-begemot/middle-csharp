using MiddleCsharp.Contracts;

namespace MiddleCsharp.Bookings.Application.Messaging;

/// <summary>
/// Port for the outbound integration events. The Kafka implementation lives in
/// Infrastructure; Application only knows the contract.
/// </summary>
public interface IBookingEventPublisher
{
    Task PublishConfirmedAsync(
        BookingConfirmed message,
        CancellationToken cancellationToken = default);

    Task PublishCancelledAsync(
        BookingCancelled message,
        CancellationToken cancellationToken = default);
}
