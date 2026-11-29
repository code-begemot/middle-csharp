using System.Text.Json;
using Confluent.Kafka;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiddleCsharp.Bookings.Application.Messaging;
using MiddleCsharp.Contracts;

namespace MiddleCsharp.Bookings.Infrastructure.Messaging;

/// <summary>
/// Subscriber for the compensation topic. Each message gets its own DI scope because the
/// repositories and the DbContext are scoped; offsets are committed only after a
/// successful handling, with a bounded retry for transient failures.
/// </summary>
internal sealed class BookingRejectedConsumer : BackgroundService
{
    private const int MaxProcessingAttempts = 5;

    private readonly KafkaOptions _options;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<BookingRejectedConsumer> _logger;

    public BookingRejectedConsumer(
        IOptions<KafkaOptions> options,
        IServiceScopeFactory scopeFactory,
        ILogger<BookingRejectedConsumer> logger)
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
        consumer.Subscribe(KafkaTopics.BookingRejected);

        _logger.LogInformation(
            "Kafka consumer started: group {ConsumerGroup}, topic {Topic}",
            _options.ConsumerGroup,
            KafkaTopics.BookingRejected);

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
        var key = result.Message.Key;
        var value = result.Message.Value;

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredService<IBookingRejectedHandler>();

            if (result.Topic != KafkaTopics.BookingRejected)
            {
                _logger.LogWarning("Ignoring a message from an unknown topic {Topic}", result.Topic);
                return MessageOutcome.Skipped;
            }

            var message = JsonSerializer.Deserialize<BookingRejected>(value, KafkaJson.Options)
                ?? throw new JsonException("BookingRejected payload is empty.");

            await handler.HandleRejectedAsync(message, cancellationToken);
            return MessageOutcome.Processed;
        }
        catch (JsonException exception)
        {
            // A malformed message can never succeed; commit it to keep the partition moving.
            _logger.LogError(
                exception,
                "Ignoring malformed {Topic} message with key {Key}",
                result.Topic,
                key);

            return MessageOutcome.Skipped;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Failed to process {Topic} message with key {Key}",
                result.Topic,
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
