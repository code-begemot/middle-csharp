using System.Text.Json;
using Microsoft.Extensions.Logging;
using MiddleCsharp.Bookings.Application.Abstractions.Persistence;
using MiddleCsharp.Bookings.Application.Concurrency;
using MiddleCsharp.Bookings.Domain.Entities;
using MiddleCsharp.Bookings.Domain.Enums;
using MiddleCsharp.Contracts;

namespace MiddleCsharp.Bookings.Application.Processing;

internal sealed class BookingProcessor
{
    private readonly IBookingRepository _bookings;
    private readonly IOutboxRepository _outbox;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IBookingStateLock _bookingStateLock;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<BookingProcessor> _logger;

    public BookingProcessor(
        IBookingRepository bookings,
        IOutboxRepository outbox,
        IUnitOfWork unitOfWork,
        IBookingStateLock bookingStateLock,
        TimeProvider timeProvider,
        ILogger<BookingProcessor> logger)
    {
        _bookings = bookings;
        _outbox = outbox;
        _unitOfWork = unitOfWork;
        _bookingStateLock = bookingStateLock;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<bool> ProcessAsync(Guid bookingId, CancellationToken cancellationToken)
    {
        var eventId = Guid.Empty;
        var processedAt = default(DateTime);

        try
        {
            // The lock serializes the state transition with creation and cancellation.
            // Kafka publishing is not part of it: the event is written to the outbox in
            // the same transaction and delivered by OutboxPublishService afterwards.
            await _bookingStateLock.WaitAsync(cancellationToken);

            try
            {
                _unitOfWork.ClearChanges();

                var booking = await _bookings.GetByIdForUpdateAsync(bookingId, cancellationToken);

                if (booking is null || booking.Status != BookingStatus.Pending)
                {
                    _logger.LogWarning(
                        "Booking {BookingId} was skipped because it is missing or no longer pending",
                        bookingId);

                    return false;
                }

                processedAt = _timeProvider.GetUtcNow().UtcDateTime;
                eventId = booking.EventId;

                booking.Confirm(processedAt);

                var message = new BookingConfirmed(
                    booking.Id,
                    booking.EventId,
                    booking.UserId,
                    Booking.SeatsPerBooking,
                    processedAt);

                await _outbox.AddAsync(
                    OutboxMessage.Create(
                        KafkaTopics.BookingConfirmed,
                        booking.EventId.ToString(),
                        JsonSerializer.Serialize(message, KafkaJson.Options),
                        processedAt),
                    cancellationToken);

                // The booking row and the outbox row are saved by one transaction, so a
                // confirmed booking always has a queued BookingConfirmed message.
                await _unitOfWork.SaveChangesAsync(cancellationToken);
            }
            finally
            {
                _bookingStateLock.Release();
            }

            _logger.LogInformation(
                "Booking {BookingId} for event {EventId} confirmed at {ProcessedAt} and queued for publishing",
                bookingId,
                eventId,
                processedAt);

            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            // A transient failure rolls the transaction back; the booking stays Pending
            // and the next poll retries it instead of rejecting a valid booking.
            _unitOfWork.ClearChanges();

            _logger.LogError(
                exception,
                "Failed to process booking {BookingId}; it stays pending and will be retried",
                bookingId);

            return false;
        }
    }
}
