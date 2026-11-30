using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiddleCsharp.Bookings.Application.Abstractions.Persistence;
using MiddleCsharp.Bookings.Application.Options;

namespace MiddleCsharp.Bookings.Application.Messaging;

/// <summary>
/// Publishes the transactional outbox. The booking services only insert a row in the
/// same transaction as the state change; this worker delivers the messages afterwards,
/// outside the booking lock, and survives a broker outage without losing the event.
/// Rows stay unpublished until Kafka acknowledges them, so delivery is at-least-once.
/// </summary>
public sealed class OutboxPublishService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IBookingEventPublisher _publisher;
    private readonly OutboxOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<OutboxPublishService> _logger;

    public OutboxPublishService(
        IServiceScopeFactory scopeFactory,
        IBookingEventPublisher publisher,
        IOptions<OutboxOptions> options,
        TimeProvider timeProvider,
        ILogger<OutboxPublishService> logger)
    {
        _scopeFactory = scopeFactory;
        _publisher = publisher;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "Outbox publisher started: poll {PollingInterval}, batch {BatchSize}",
            _options.PollingInterval,
            _options.BatchSize);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await PublishPendingAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Unexpected error while publishing the outbox");
            }

            try
            {
                await Task.Delay(_options.PollingInterval, _timeProvider, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }

        _logger.LogInformation("Outbox publisher stopped");
    }

    internal async Task<int> PublishPendingAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var outbox = scope.ServiceProvider.GetRequiredService<IOutboxRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var pending = await outbox.GetPendingAsync(_options.BatchSize, cancellationToken);

        if (pending.Count == 0)
        {
            return 0;
        }

        var publishedAt = _timeProvider.GetUtcNow().UtcDateTime;

        foreach (var message in pending)
        {
            await _publisher.PublishAsync(
                message.Topic,
                message.Key,
                message.Payload,
                cancellationToken);

            message.MarkPublished(publishedAt);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogDebug("Published {Count} outbox messages", pending.Count);

        return pending.Count;
    }
}
