using Confluent.Kafka;
using Confluent.Kafka.Admin;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiddleCsharp.Contracts;

namespace MiddleCsharp.Events.Infrastructure.Messaging;

/// <summary>
/// Creates the booking topics at startup. A failed attempt is retried with backoff, so
/// the system recovers on its own when the broker was not ready yet. Topics that already
/// exist are treated as success, which makes the operation idempotent.
/// </summary>
internal sealed class KafkaTopicInitializer : BackgroundService
{
    private static readonly TimeSpan InitialRetryDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(30);

    private static readonly string[] Topics =
    [
        KafkaTopics.BookingConfirmed,
        KafkaTopics.BookingCancelled,
        KafkaTopics.BookingRejected
    ];

    private readonly KafkaOptions _options;
    private readonly ILogger<KafkaTopicInitializer> _logger;

    public KafkaTopicInitializer(
        IOptions<KafkaOptions> options,
        ILogger<KafkaTopicInitializer> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var retryDelay = InitialRetryDelay;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CreateTopicsAsync(stoppingToken);

                _logger.LogInformation(
                    "Kafka topics are ready: {Topics}",
                    string.Join(", ", Topics));

                return;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (CreateTopicsException exception)
            {
                // CreateTopicsAsync reports a per-topic result. Topics that already exist
                // are fine; a new topic added in a later release must still be created.
                var failed = exception.Results
                    .Where(result => result.Error.Code is not (ErrorCode.NoError or ErrorCode.TopicAlreadyExists))
                    .ToList();

                if (failed.Count == 0)
                {
                    _logger.LogInformation(
                        "Kafka topics already exist or were created by this run: {Topics}",
                        string.Join(", ", exception.Results.Select(result => result.Topic)));

                    return;
                }

                _logger.LogWarning(
                    exception,
                    "Could not create Kafka topics {Topics} at {BootstrapServers}; retrying in {Delay}",
                    string.Join(", ", failed.Select(result => result.Topic)),
                    _options.BootstrapServers,
                    retryDelay);
            }
            catch (Exception exception)
            {
                _logger.LogWarning(
                    exception,
                    "Could not create Kafka topics at {BootstrapServers}; retrying in {Delay}",
                    _options.BootstrapServers,
                    retryDelay);
            }

            try
            {
                await Task.Delay(retryDelay, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }

            retryDelay = TimeSpan.FromSeconds(
                Math.Min(retryDelay.TotalSeconds * 2, MaxRetryDelay.TotalSeconds));
        }
    }

    private async Task CreateTopicsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var config = new AdminClientConfig
        {
            BootstrapServers = _options.BootstrapServers
        };

        using var admin = new AdminClientBuilder(config).Build();

        await admin.CreateTopicsAsync(
            Topics.Select(name => new TopicSpecification
            {
                Name = name,
                NumPartitions = 3,
                ReplicationFactor = 1
            }),
            new CreateTopicsOptions
            {
                RequestTimeout = TimeSpan.FromSeconds(10)
            });
    }
}
