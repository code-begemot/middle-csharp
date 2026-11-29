using MiddleCsharp.Contracts;
using MiddleCsharp.Events.Application.Messaging;

namespace MiddleCsharp.Events.Tests;

internal sealed class FakeBookingRejectedPublisher : IBookingRejectedPublisher
{
    public List<BookingRejected> Rejected { get; } = [];

    public Exception? PublishException { get; set; }

    public Task PublishRejectedAsync(
        BookingRejected message,
        CancellationToken cancellationToken = default)
    {
        if (PublishException is not null)
        {
            throw PublishException;
        }

        Rejected.Add(message);
        return Task.CompletedTask;
    }
}
