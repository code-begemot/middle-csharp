using Microsoft.Extensions.Logging;
using MiddleCsharp.Bookings.Application.Abstractions.Persistence;
using MiddleCsharp.Bookings.Application.Concurrency;
using MiddleCsharp.Bookings.Application.Messaging;
using MiddleCsharp.Bookings.Domain.Enums;
using MiddleCsharp.Contracts;

namespace MiddleCsharp.Bookings.Application.Processing;

internal sealed class BookingProcessor
{
    private const int SeatsPerBooking = 1;

    private readonly IBookingRepository _bookings;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IBookingStateLock _bookingStateLock;
    private readonly IBookingEventPublisher _publisher;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<BookingProcessor> _logger;

    public BookingProcessor(
        IBookingRepository bookings,
        IUnitOfWork unitOfWork,
        IBookingStateLock bookingStateLock,
        IBookingEventPublisher publisher,
        TimeProvider timeProvider,
        ILogger<BookingProcessor> logger)
    {
        _bookings = bookings;
        _unitOfWork = unitOfWork;
        _bookingStateLock = bookingStateLock;
        _publisher = publisher;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<bool> ProcessAsync(Guid bookingId, CancellationToken cancellationToken)
    {
        try
        {
            // The same lock serializes confirmation with creation and cancellation,
            // so a booking cancelled by a user cannot be confirmed afterwards.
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

                var processedAt = _timeProvider.GetUtcNow().UtcDateTime;
                booking.Confirm(processedAt);
                await _unitOfWork.SaveChangesAsync(cancellationToken);

                // The status is committed first; Kafka is told only afterwards.
                await PublishConfirmedAsync(booking.Id, booking.EventId, booking.UserId, processedAt, cancellationToken);

                _logger.LogInformation(
                    "Booking {BookingId} for event {EventId} confirmed at {ProcessedAt}",
                    booking.Id,
                    booking.EventId,
                    processedAt);

                return true;
            }
            finally
            {
                _bookingStateLock.Release();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to process booking {BookingId}", bookingId);
            return await RejectAfterFailureAsync(bookingId, cancellationToken);
        }
    }

    private async Task PublishConfirmedAsync(
        Guid bookingId,
        Guid eventId,
        Guid userId,
        DateTime confirmedAt,
        CancellationToken cancellationToken)
    {
        try
        {
            await _publisher.PublishConfirmedAsync(
                new BookingConfirmed(bookingId, eventId, userId, SeatsPerBooking, confirmedAt),
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            // The booking is already confirmed in the Bookings database. Losing the
            // message is an accepted at-most-once trade-off for this sprint.
            _logger.LogError(
                exception,
                "Booking {BookingId} was confirmed but BookingConfirmed was not published",
                bookingId);
        }
    }

    private async Task<bool> RejectAfterFailureAsync(
        Guid bookingId,
        CancellationToken cancellationToken)
    {
        try
        {
            await _bookingStateLock.WaitAsync(cancellationToken);

            try
            {
                _unitOfWork.ClearChanges();

                var booking = await _bookings.GetByIdForUpdateAsync(bookingId, cancellationToken);

                if (booking is null || booking.Status != BookingStatus.Pending)
                {
                    return false;
                }

                var processedAt = _timeProvider.GetUtcNow().UtcDateTime;
                booking.Reject(processedAt);
                await _unitOfWork.SaveChangesAsync(cancellationToken);

                _logger.LogWarning(
                    "Booking {BookingId} rejected at {ProcessedAt} after processing error",
                    booking.Id,
                    processedAt);

                return true;
            }
            finally
            {
                _bookingStateLock.Release();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception rejectException)
        {
            _logger.LogError(
                rejectException,
                "Failed to reject booking {BookingId} after processing error",
                bookingId);

            return false;
        }
    }
}
