using Microsoft.Extensions.Logging;
using MiddleCsharp.Bookings.Application.Abstractions.Persistence;
using MiddleCsharp.Bookings.Application.Concurrency;
using MiddleCsharp.Bookings.Application.Messaging;
using MiddleCsharp.Bookings.Domain.Entities;
using MiddleCsharp.Bookings.Domain.Enums;
using MiddleCsharp.Contracts;

namespace MiddleCsharp.Bookings.Application.Processing;

internal sealed class BookingProcessor
{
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
            BookingConfirmed? message = null;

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

                message = new BookingConfirmed(
                    booking.Id,
                    booking.EventId,
                    booking.UserId,
                    Booking.SeatsPerBooking,
                    processedAt);

                // Publish while the state is still locked. Otherwise a user could cancel
                // the freshly confirmed booking and publish BookingCancelled before this
                // BookingConfirmed is enqueued, leaving a permanently reserved seat.
                await PublishConfirmedAsync(message, cancellationToken);
            }
            finally
            {
                _bookingStateLock.Release();
            }

            _logger.LogInformation(
                "Booking {BookingId} for event {EventId} confirmed at {ProcessedAt}",
                message!.BookingId,
                message.EventId,
                message.ConfirmedAt);

            return true;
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
        BookingConfirmed message,
        CancellationToken cancellationToken)
    {
        try
        {
            await _publisher.PublishConfirmedAsync(message, cancellationToken);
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
                message.BookingId);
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
