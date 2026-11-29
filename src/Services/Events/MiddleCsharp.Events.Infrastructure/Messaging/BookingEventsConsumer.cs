using System.Text.Json;
using Confluent.Kafka;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiddleCsharp.Contracts;
using MiddleCsharp.Events.Application.Messaging;

namespace MiddleCsharp.Events.Infrastructure.Messaging;

/// <summary>
/// Long-running Kafka subscriber. The Confluent consumer is blocking, so the loop
/// runs on the background-service thread. Each message gets its own DI scope because
/// the repositories and the DbContext are scoped, while the hosted service is a singleton.
/// Offsets are committed only after the handler succeeds; a transient failure seeks back
/// and retries a bounded number of times instead of losing the message.
/// </summary>
internal sealed class BookingEventsConsumer : BackgroundService
{
    private const int MaxProcessingAttempts = 5;

    private readonly KafkaOptions _options;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<BookingEventsConsumer> _logger;

    public BookingEventsConsumer(
        IOptions<KafkaOptions> options,
        IServiceScopeFactory scopeFactory,
        ILogger<BookingEventsConsumer> logger)
    {
        _options = options.Value;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var config = new ConsumerConfig
        {
            BootstrapServers = _options.BootstrapServers,
            GroupId = _options.ConsumerGroup,
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false,
            AllowAutoCreateTopics = false
        };

        using var consumer = new ConsumerBuilder<string, string>(config).Build();
        consumer.Subscribe(new[] { KafkaTopics.BookingConfirmed, KafkaTopics.BookingCancelled });

        _logger.LogInformation(
            "Kafka consumer started: group {ConsumerGroup}, topics {Topics}",
            _options.ConsumerGroup,
            string.Join(", ", KafkaTopics.BookingConfirmed, KafkaTopics.BookingCancelled));

        var attempts = 0;
        TopicPartitionOffset? failingOffset = null;

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                ConsumeResult<string, string>? result;

                try
                {
                    result = consumer.Consume(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (ConsumeException exception)
                {
                    _logger.LogError(
                        exception,
                        "Kafka consume error: {Reason}",
                        exception.Error.Reason);

                    await DelayAfterErrorAsync(stoppingToken);
                    continue;
                }

                if (result?.Message is null)
                {
                    continue;
                }

                MessageOutcome outcome;

                try
                {
                    outcome = await ProcessAsync(result, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }

                if (outcome == MessageOutcome.Retry)
                {
                    if (failingOffset != result.TopicPartitionOffset)
                    {
                        failingOffset = result.TopicPartitionOffset;
                        attempts = 0;
                    }

                    attempts++;

                    if (attempts < MaxProcessingAttempts)
                    {
                        _logger.LogWarning(
                            "Retrying {Topic} partition {Partition} at {Offset} (attempt {Attempt}/{Attempts})",
                            result.Topic,
                            result.Partition.Value,
                            result.Offset.Value,
                            attempts,
                            MaxProcessingAttempts);

                        consumer.Seek(result.TopicPartitionOffset);
                        await DelayAfterErrorAsync(stoppingToken);
                        continue;
                    }

                    _logger.LogError(
                        "Giving up on {Topic} partition {Partition} at {Offset} after {Attempts} attempts",
                        result.Topic,
                        result.Partition.Value,
                        result.Offset.Value,
                        MaxProcessingAttempts);
                }

                failingOffset = null;
                attempts = 0;

                try
                {
                    consumer.Commit(result);
                }
                catch (KafkaException exception)
                {
                    _logger.LogError(
                        exception,
                        "Failed to commit offset for {Topic} partition {Partition} at {Offset}",
                        result.Topic,
                        result.Partition.Value,
                        result.Offset.Value);
                }
            }
        }
        finally
        {
            consumer.Close();
            _logger.LogInformation("Kafka consumer stopped");
        }
    }

    private async Task<MessageOutcome> ProcessAsync(
        ConsumeResult<string, string> result,
        CancellationToken cancellationToken)
    {
        var topic = result.Topic;
        var key = result.Message.Key;
        var value = result.Message.Value;

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredService<IBookingEventHandler>();

            if (topic == KafkaTopics.BookingConfirmed)
            {
                var message = JsonSerializer.Deserialize<BookingConfirmed>(value, KafkaJson.Options)
                    ?? throw new JsonException("BookingConfirmed payload is empty.");

                await handler.HandleConfirmedAsync(message, cancellationToken);
                return MessageOutcome.Processed;
            }

            if (topic == KafkaTopics.BookingCancelled)
            {
                var message = JsonSerializer.Deserialize<BookingCancelled>(value, KafkaJson.Options)
                    ?? throw new JsonException("BookingCancelled payload is empty.");

                await handler.HandleCancelledAsync(message, cancellationToken);
                return MessageOutcome.Processed;
            }

            _logger.LogWarning("Ignoring a message from an unknown topic {Topic}", topic);
            return MessageOutcome.Skipped;
        }
        catch (JsonException exception)
        {
            // A malformed message can never succeed; commit it to keep the partition moving.
            _logger.LogError(
                exception,
                "Ignoring malformed {Topic} message with key {Key}",
                topic,
                key);

            return MessageOutcome.Skipped;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            // A transient failure (for example the database is down) must not lose the
            // message: report it and let the loop seek back and retry.
            _logger.LogError(
                exception,
                "Failed to process {Topic} message with key {Key}",
                topic,
                key);

            return MessageOutcome.Retry;
        }
    }

    private static async Task DelayAfterErrorAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private enum MessageOutcome
    {
        Processed,
        Skipped,
        Retry
    }
}
