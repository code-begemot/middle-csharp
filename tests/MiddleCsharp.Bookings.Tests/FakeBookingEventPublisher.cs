using MiddleCsharp.Bookings.Application.Messaging;
using MiddleCsharp.Contracts;

namespace MiddleCsharp.Bookings.Tests;

internal sealed class FakeBookingEventPublisher : IBookingEventPublisher
{
    public List<BookingConfirmed> Confirmed { get; } = [];

    public List<BookingCancelled> Cancelled { get; } = [];

    public Exception? PublishException { get; set; }

    public Task PublishConfirmedAsync(
        BookingConfirmed message,
        CancellationToken cancellationToken = default)
    {
        if (PublishException is not null)
        {
            throw PublishException;
        }

        Confirmed.Add(message);
        return Task.CompletedTask;
    }

    public Task PublishCancelledAsync(
        BookingCancelled message,
        CancellationToken cancellationToken = default)
    {
        if (PublishException is not null)
        {
            throw PublishException;
        }

        Cancelled.Add(message);
        return Task.CompletedTask;
    }
}
