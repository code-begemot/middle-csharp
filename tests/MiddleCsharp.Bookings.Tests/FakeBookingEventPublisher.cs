using MiddleCsharp.Bookings.Application.Messaging;

namespace MiddleCsharp.Bookings.Tests;

internal sealed class FakeBookingEventPublisher : IBookingEventPublisher
{
    public List<PublishedMessage> Published { get; } = [];

    public Exception? PublishException { get; set; }

    public Task PublishAsync(
        string topic,
        string key,
        string payload,
        CancellationToken cancellationToken = default)
    {
        if (PublishException is not null)
        {
            throw PublishException;
        }

        Published.Add(new PublishedMessage(topic, key, payload));

        return Task.CompletedTask;
    }
}

internal sealed record PublishedMessage(string Topic, string Key, string Payload);
