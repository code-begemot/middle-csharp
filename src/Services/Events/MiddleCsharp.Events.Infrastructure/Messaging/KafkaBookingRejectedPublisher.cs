using System.Text.Json;
using Confluent.Kafka;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiddleCsharp.Contracts;
using MiddleCsharp.Events.Application.Messaging;

namespace MiddleCsharp.Events.Infrastructure.Messaging;

/// <summary>
/// Singleton Kafka producer for the feedback topic. It is created once per process and
/// disposed with the host. The key is the event id, which keeps all messages of one
/// event in a single partition.
/// </summary>
internal sealed class KafkaBookingRejectedPublisher : IBookingRejectedPublisher, IDisposable
{
    private const int PublishAttempts = 5;

    private readonly IProducer<string, string> _producer;
    private readonly ILogger<KafkaBookingRejectedPublisher> _logger;
    private bool _disposed;

    public KafkaBookingRejectedPublisher(
        IOptions<KafkaOptions> options,
        ILogger<KafkaBookingRejectedPublisher> logger)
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

    public Task PublishRejectedAsync(
        BookingRejected message,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var payload = JsonSerializer.Serialize(message, KafkaJson.Options);

        return ProduceAsync(
            KafkaTopics.BookingRejected,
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
                // Topics are created by this service at startup. If the producer wins the
                // race, wait briefly and retry instead of dropping the rejection.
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
