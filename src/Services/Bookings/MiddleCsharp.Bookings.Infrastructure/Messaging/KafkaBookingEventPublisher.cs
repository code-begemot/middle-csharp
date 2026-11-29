using System.Text.Json;
using Confluent.Kafka;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiddleCsharp.Bookings.Application.Messaging;
using MiddleCsharp.Contracts;

namespace MiddleCsharp.Bookings.Infrastructure.Messaging;

/// <summary>
/// Singleton Kafka producer. The producer is a heavy, thread-safe object: it is
/// created once here and disposed with the host. The message key is the event id,
/// so all bookings of one event land in the same partition and stay ordered.
/// </summary>
internal sealed class KafkaBookingEventPublisher : IBookingEventPublisher, IDisposable
{
    private const int PublishAttempts = 5;

    private readonly IProducer<string, string> _producer;
    private readonly ILogger<KafkaBookingEventPublisher> _logger;
    private bool _disposed;

    public KafkaBookingEventPublisher(
        IOptions<KafkaOptions> options,
        ILogger<KafkaBookingEventPublisher> logger)
    {
        _logger = logger;

        var config = new ProducerConfig
        {
            BootstrapServers = options.Value.BootstrapServers,
            Acks = Acks.All,
            EnableIdempotence = true,
            AllowAutoCreateTopics = false,
            MessageTimeoutMs = 10_000
        };

        _producer = new ProducerBuilder<string, string>(config).Build();
    }

    public Task PublishConfirmedAsync(
        BookingConfirmed message,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var payload = JsonSerializer.Serialize(message, KafkaJson.Options);

        return ProduceAsync(
            KafkaTopics.BookingConfirmed,
            new Message<string, string>
            {
                Key = message.EventId.ToString(),
                Value = payload
            },
            cancellationToken);
    }

    public Task PublishCancelledAsync(
        BookingCancelled message,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var payload = JsonSerializer.Serialize(message, KafkaJson.Options);

        return ProduceAsync(
            KafkaTopics.BookingCancelled,
            new Message<string, string>
            {
                Key = message.EventId.ToString(),
                Value = payload
            },
            cancellationToken);
    }

    private async Task ProduceAsync(
        string topic,
        Message<string, string> message,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= PublishAttempts; attempt++)
        {
            try
            {
                var delivery = await _producer.ProduceAsync(topic, message, cancellationToken);

                _logger.LogInformation(
                    "Published {Topic} for event {EventId} to partition {Partition} at offset {Offset}",
                    topic,
                    message.Key,
                    delivery.Partition.Value,
                    delivery.Offset.Value);

                return;
            }
            catch (ProduceException<string, string> exception)
                when (exception.Error.Code == ErrorCode.UnknownTopicOrPart &&
                      attempt < PublishAttempts)
            {
                // The Events service creates the topic at startup. If this producer
                // wins the race, wait briefly and retry instead of failing the booking.
                _logger.LogWarning(
                    "Topic {Topic} is not available yet (attempt {Attempt}/{Attempts})",
                    topic,
                    attempt,
                    PublishAttempts);

                await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
            }
        }

        throw new InvalidOperationException($"Could not publish a message to topic '{topic}'.");
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        try
        {
            _producer.Flush(TimeSpan.FromSeconds(5));
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Failed to flush the Kafka producer during shutdown");
        }
        finally
        {
            _producer.Dispose();
        }
    }
}
