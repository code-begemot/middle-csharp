using Confluent.Kafka;
using Confluent.Kafka.Admin;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiddleCsharp.Contracts;

namespace MiddleCsharp.Events.Infrastructure.Messaging;

/// <summary>
/// Creates the booking topics before the consumer subscribes. It runs as a plain
/// <see cref="IHostedService"/> so the host awaits it; a failure is logged and does
/// not stop the service, because the broker may still come up later.
/// </summary>
internal sealed class KafkaTopicInitializer : IHostedService
{
    private readonly KafkaOptions _options;
    private readonly ILogger<KafkaTopicInitializer> _logger;

    public KafkaTopicInitializer(
        IOptions<KafkaOptions> options,
        ILogger<KafkaTopicInitializer> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var config = new AdminClientConfig
        {
            BootstrapServers = _options.BootstrapServers
        };

        using var admin = new AdminClientBuilder(config).Build();

        try
        {
            await admin.CreateTopicsAsync(
                new[]
                {
                    new TopicSpecification
                    {
                        Name = KafkaTopics.BookingConfirmed,
                        NumPartitions = 3,
                        ReplicationFactor = 1
                    },
                    new TopicSpecification
                    {
                        Name = KafkaTopics.BookingCancelled,
                        NumPartitions = 3,
                        ReplicationFactor = 1
                    }
                },
                new CreateTopicsOptions
                {
                    RequestTimeout = TimeSpan.FromSeconds(10)
                });

            _logger.LogInformation("Kafka topics created: {Topics}", string.Join(", ", KafkaTopics.BookingConfirmed, KafkaTopics.BookingCancelled));
        }
        catch (CreateTopicsException exception)
            when (exception.Results.All(result => result.Error.Code == ErrorCode.TopicAlreadyExists))
        {
            _logger.LogInformation("Kafka topics already exist; nothing to create");
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "Could not create Kafka topics at {BootstrapServers}; the consumer will keep retrying",
                _options.BootstrapServers);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
